using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RoundLab.Application.Export;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Infrastructure.Storage;

public sealed class ProcessedMatchStore : IProcessedMatchStore
{
    public async Task SaveAsync(ProcessedMatchData data, string path, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(data, RoundExportService.JsonOptions);
        await File.WriteAllTextAsync(path, json, cancellationToken);
    }

    public async Task<ProcessedMatchData> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        var data = await JsonSerializer.DeserializeAsync<ProcessedMatchData>(stream, RoundExportService.JsonOptions, cancellationToken)
                   ?? throw new InvalidOperationException("Processed match data is empty.");

        if (data.SchemaVersion > ProcessedMatchData.CurrentSchemaVersion)
            throw new InvalidOperationException(
                $"Cached data schema {data.SchemaVersion} is newer than this RoundLab build supports ({ProcessedMatchData.CurrentSchemaVersion}).");

        return data;
    }

    public async Task<bool> ValidateAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(path))
                return false;
            var data = await LoadAsync(path, cancellationToken);
            return data.SchemaVersion > 0 && data.Rounds.Count >= 0 && !string.IsNullOrWhiteSpace(data.MapName);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// Compressed binary position stream.
/// File format: magic "RLPS" (4), version int32, sampleRate int32, then gzip of samples.
/// Each sample: tick i32, playerId i32, x,y,z,pitch,yaw f32, flags u8, health u8, armour u8, weaponLen u8, weapon utf8.
/// </summary>
public sealed class PositionStreamStore : IPositionStreamStore
{
    private const uint Magic = 0x53504C52; // "RLPS" LE
    private const int Version = 1;

    public async Task WriteAsync(string path, IEnumerable<PositionSample> samples, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await WriteHeaderAsync(fs, 16, cancellationToken);
        await using (var gzip = new GZipStream(fs, CompressionLevel.Optimal, leaveOpen: true))
        await using (var writer = new BinaryWriter(gzip, Encoding.UTF8, leaveOpen: true))
        {
            foreach (var sample in samples)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteSample(writer, sample);
            }
        }
    }

    public async Task AppendAsync(string path, IReadOnlyList<PositionSample> samples, CancellationToken cancellationToken = default)
    {
        // For simplicity during parsing we write in one pass; append rewrites by reading+writing.
        var existing = new List<PositionSample>();
        if (File.Exists(path))
        {
            await foreach (var s in ReadAsync(path, cancellationToken))
                existing.Add(s);
        }

        existing.AddRange(samples);
        await WriteAsync(path, existing, cancellationToken);
    }

    public async IAsyncEnumerable<PositionSample> ReadAsync(
        string path,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        var header = new byte[12];
        if (await fs.ReadAsync(header.AsMemory(0, 12), cancellationToken) != 12)
            yield break;

        var magic = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (magic != Magic)
            throw new InvalidOperationException("Invalid position stream file.");

        await using var gzip = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new BinaryReader(gzip, Encoding.UTF8, leaveOpen: true);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PositionSample sample;
            try
            {
                sample = ReadSample(reader);
            }
            catch (EndOfStreamException)
            {
                yield break;
            }

            yield return sample;
        }
    }

    public async Task<IReadOnlyList<PositionSample>> ReadRoundAsync(
        string path,
        int startTick,
        int endTick,
        CancellationToken cancellationToken = default)
    {
        var list = new List<PositionSample>();
        await foreach (var sample in ReadAsync(path, cancellationToken))
        {
            if (sample.Tick < startTick)
                continue;
            if (sample.Tick > endTick)
                break;
            list.Add(sample);
        }

        return list;
    }

    private static async Task WriteHeaderAsync(Stream stream, int sampleRate, CancellationToken ct)
    {
        var header = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0), Magic);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), Version);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), sampleRate);
        await stream.WriteAsync(header, ct);
    }

    private static void WriteSample(BinaryWriter writer, PositionSample sample)
    {
        writer.Write(sample.Tick);
        writer.Write(sample.PlayerId);
        writer.Write(sample.Position.X);
        writer.Write(sample.Position.Y);
        writer.Write(sample.Position.Z);
        writer.Write(sample.View.Pitch);
        writer.Write(sample.View.Yaw);
        byte flags = 0;
        if (sample.IsAlive) flags |= 1;
        flags |= (byte)(((int)sample.Team & 0x3) << 1);
        writer.Write(flags);
        writer.Write(sample.Health);
        writer.Write(sample.Armour);
        var weapon = sample.ActiveWeapon ?? string.Empty;
        var bytes = Encoding.UTF8.GetBytes(weapon);
        var len = Math.Min(bytes.Length, 255);
        writer.Write((byte)len);
        writer.Write(bytes, 0, len);
    }

    private static PositionSample ReadSample(BinaryReader reader)
    {
        var tick = reader.ReadInt32();
        var playerId = reader.ReadInt32();
        var x = reader.ReadSingle();
        var y = reader.ReadSingle();
        var z = reader.ReadSingle();
        var pitch = reader.ReadSingle();
        var yaw = reader.ReadSingle();
        var flags = reader.ReadByte();
        var health = reader.ReadByte();
        var armour = reader.ReadByte();
        var len = reader.ReadByte();
        var weapon = len == 0 ? null : Encoding.UTF8.GetString(reader.ReadBytes(len));

        return new PositionSample
        {
            Tick = tick,
            PlayerId = playerId,
            Position = new Vector3(x, y, z),
            View = new ViewAngles(pitch, yaw),
            IsAlive = (flags & 1) != 0,
            Team = (TeamSide)((flags >> 1) & 0x3),
            Health = health,
            Armour = armour,
            ActiveWeapon = weapon
        };
    }
}

public sealed class FileHashService : IFileHashService
{
    public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, useAsync: true);
        var hash = await System.Security.Cryptography.SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

public sealed class StoragePaths : IStoragePaths
{
    public StoragePaths(string? root = null)
    {
        Root = root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RoundLab");
    }

    public string Root { get; }
    public string DatabasePath => Path.Combine(Root, "roundlab.db");
    public string MatchesDirectory => Path.Combine(Root, "matches");
    public string MapsDirectory => Path.Combine(Root, "maps");
    public string LogsDirectory => Path.Combine(Root, "logs");
    public string MatchDirectory(Guid matchId) => Path.Combine(MatchesDirectory, matchId.ToString("N"));

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(MatchesDirectory);
        Directory.CreateDirectory(MapsDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
