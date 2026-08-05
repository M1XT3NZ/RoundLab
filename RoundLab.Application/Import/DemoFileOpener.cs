using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using ICSharpCode.SharpZipLib.BZip2;
using Microsoft.Extensions.Logging;
using RoundLab.Application.Interfaces;

namespace RoundLab.Application.Import;

public sealed class DemoFileOpener : IDemoFileOpener
{
    private static readonly byte[] PbDems2Magic = "PBDEMS2"u8.ToArray();
    private static readonly byte[] BZip2Magic = "BZh"u8.ToArray();
    private static readonly byte[] GzipMagic = [0x1F, 0x8B];

    /// <summary>Overall import fraction range reserved for decompression.</summary>
    public const double DecompressProgressStart = 0.02;
    public const double DecompressProgressEnd = 0.18;

    private readonly ILogger<DemoFileOpener> _logger;

    public DemoFileOpener(ILogger<DemoFileOpener> logger) => _logger = logger;

    public async Task<OpenedDemoFile> OpenAsync(
        string path,
        string? workingDirectory = null,
        IProgress<DemoParseProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Demo file does not exist.", path);

        var header = new byte[8];
        await using (var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
        {
            var read = await probe.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
            if (read < 3)
                throw new InvalidDataException("File is too small to be a CS2 demo.");
        }

        if (StartsWith(header, PbDems2Magic))
        {
            return new OpenedDemoFile
            {
                OriginalPath = path,
                ParsePath = path,
                WasDecompressed = false,
                Compression = "none"
            };
        }

        if (StartsWith(header, BZip2Magic))
        {
            var temp = await DecompressToTempAsync(
                path,
                workingDirectory,
                "bzip2",
                input => new BZip2InputStream(input),
                progress,
                cancellationToken);
            _logger.LogInformation("Decompressed bzip2 demo {Path} -> {Temp}", path, temp);
            return new OpenedDemoFile
            {
                OriginalPath = path,
                ParsePath = temp,
                TemporaryPath = temp,
                WasDecompressed = true,
                Compression = "bzip2"
            };
        }

        if (StartsWith(header, GzipMagic))
        {
            var temp = await DecompressToTempAsync(
                path,
                workingDirectory,
                "gzip",
                input => new GZipStream(input, CompressionMode.Decompress),
                progress,
                cancellationToken);
            _logger.LogInformation("Decompressed gzip demo {Path} -> {Temp}", path, temp);
            return new OpenedDemoFile
            {
                OriginalPath = path,
                ParsePath = temp,
                TemporaryPath = temp,
                WasDecompressed = true,
                Compression = "gzip"
            };
        }

        var seen = Encoding.ASCII.GetString(header.AsSpan(0, Math.Min(8, header.Length)).ToArray())
            .Replace('\0', ' ');
        throw new InvalidDataException(
            $"Unrecognized demo format (header '{seen}'). Expected an uncompressed CS2 demo (PBDEMS2) or a bzip2/gzip compressed demo.");
    }

    public static bool IsSupportedDemoPath(string path)
    {
        var name = path.AsSpan();
        return name.EndsWith(".dem", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".dem.bz2", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".bz2", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".dem.gz", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".gz", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> DecompressToTempAsync(
        string path,
        string? workingDirectory,
        string kind,
        Func<Stream, Stream> createDecompressor,
        IProgress<DemoParseProgress>? progress,
        CancellationToken cancellationToken)
    {
        var dir = workingDirectory;
        if (string.IsNullOrWhiteSpace(dir))
            dir = Path.GetTempPath();
        Directory.CreateDirectory(dir);

        var fileName = Path.GetFileName(path);
        var compressedLength = new FileInfo(path).Length;
        var tempPath = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(path)}.{kind}.{Guid.NewGuid():N}.dem");

        progress?.Report(new DemoParseProgress
        {
            Fraction = DecompressProgressStart,
            Stage = $"Decompressing {kind}",
            Detail = $"{fileName} (0%)"
        });

        // SharpZipLib bzip2 reads are largely synchronous — run off the UI thread.
        await Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            long written = 0;
            var lastReport = TimeSpan.Zero;

            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024);
            using var decompressor = createDecompressor(input);
            using var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024);

            var buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var read = decompressor.Read(buffer, 0, buffer.Length);
                    if (read == 0)
                        break;

                    output.Write(buffer, 0, read);
                    written += read;

                    if (sw.Elapsed - lastReport < TimeSpan.FromMilliseconds(100))
                        continue;

                    lastReport = sw.Elapsed;
                    ReportDecompressProgress(
                        progress,
                        kind,
                        fileName,
                        input.Position,
                        compressedLength,
                        written,
                        sw.Elapsed);
                }

                output.Flush();
            }
            catch
            {
                try { File.Delete(tempPath); } catch { /* ignore */ }
                throw;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            ReportDecompressProgress(
                progress,
                kind,
                fileName,
                compressedLength,
                compressedLength,
                written,
                sw.Elapsed,
                forceComplete: true);
        }, cancellationToken).ConfigureAwait(false);

        // Validate decompressed magic after writers are fully closed.
        await using (var verify = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var magic = new byte[7];
            var n = await verify.ReadAsync(magic, cancellationToken);
            if (n < 7 || !StartsWith(magic, PbDems2Magic))
            {
                try { File.Delete(tempPath); } catch { /* ignore */ }
                throw new InvalidDataException(
                    $"Decompressed {kind} file is not a valid CS2 demo (missing PBDEMS2 header).");
            }
        }

        progress?.Report(new DemoParseProgress
        {
            Fraction = DecompressProgressEnd,
            Stage = $"Decompressed {kind}",
            Detail = fileName
        });

        return tempPath;
    }

    private static void ReportDecompressProgress(
        IProgress<DemoParseProgress>? progress,
        string kind,
        string fileName,
        long compressedPosition,
        long compressedLength,
        long decompressedBytes,
        TimeSpan elapsed,
        bool forceComplete = false)
    {
        if (progress is null) return;

        var compressedFraction = compressedLength <= 0
            ? 0
            : Math.Clamp(compressedPosition / (double)compressedLength, 0, 1);
        if (forceComplete)
            compressedFraction = 1;

        var overall = DecompressProgressStart
                      + (DecompressProgressEnd - DecompressProgressStart) * compressedFraction;

        var compressedMb = compressedPosition / (1024.0 * 1024.0);
        var totalMb = Math.Max(compressedLength, 1) / (1024.0 * 1024.0);
        var outMb = decompressedBytes / (1024.0 * 1024.0);
        var pct = compressedFraction * 100.0;

        progress.Report(new DemoParseProgress
        {
            Fraction = overall,
            Stage = $"Decompressing {kind}",
            Detail = $"{fileName} — {pct:0}% ({compressedMb:0.0}/{totalMb:0.0} MB → {outMb:0.0} MB) · {elapsed.TotalSeconds:0.0}s",
            Elapsed = elapsed
        });
    }

    private static bool StartsWith(byte[] data, byte[] prefix)
    {
        if (data.Length < prefix.Length) return false;
        for (var i = 0; i < prefix.Length; i++)
        {
            if (data[i] != prefix[i]) return false;
        }

        return true;
    }
}
