using RoundLab.Application.Export;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;
using RoundLab.Infrastructure.DependencyInjection;
using RoundLab.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace RoundLab.Tests.Unit;

public class AnnotationSerializationTests
{
    [Fact]
    public void Round_trips_annotation_json()
    {
        var annotation = new Annotation
        {
            Id = Guid.NewGuid(),
            MatchId = Guid.NewGuid(),
            RoundNumber = 3,
            Tick = 1200,
            TimeSeconds = 18.75f,
            MapPosition = new Vector3(100, -50, 10),
            PlayerId = 7,
            Title = "Early rotate",
            Description = "CT left B empty",
            Category = AnnotationCategory.Rotation,
            CreatedAt = DateTimeOffset.Parse("2026-01-01T12:00:00Z")
        };

        var json = AnnotationSerializer.Serialize(annotation);
        var back = AnnotationSerializer.Deserialize(json);

        Assert.Equal(annotation.Id, back.Id);
        Assert.Equal(annotation.Title, back.Title);
        Assert.Equal(annotation.Category, back.Category);
        Assert.Equal(annotation.MapPosition!.Value.X, back.MapPosition!.Value.X);
        Assert.Equal(annotation.RoundNumber, back.RoundNumber);
    }

    [Fact]
    public async Task Export_and_import_round_package()
    {
        var match = new ProcessedMatchData
        {
            MatchId = Guid.NewGuid(),
            MapName = "de_mirage",
            DemoFileName = "test.dem",
            TickRate = 64,
            Players = [new PlayerInfo { PlayerId = 1, Name = "Alice", Team = TeamSide.Terrorist }],
            Rounds =
            [
                new RoundData { RoundNumber = 1, StartTick = 0, EndTick = 1000, Winner = TeamSide.Terrorist }
            ],
            Events =
            [
                new DemoEvent { Id = 1, Type = DemoEventType.Kill, RoundNumber = 1, Tick = 100, ActorPlayerId = 1 }
            ],
            Annotations =
            [
                new Annotation { MatchId = Guid.Empty, RoundNumber = 1, Title = "Note", Category = AnnotationCategory.Question }
            ]
        };

        var path = Path.Combine(Path.GetTempPath(), $"roundlab-test-{Guid.NewGuid():N}.roundlab");
        try
        {
            var service = new RoundExportService();
            await service.ExportRoundAsync(match, 1, path);
            var imported = await service.ImportPackageAsync(path);

            Assert.Equal("de_mirage", imported.MapName);
            Assert.Single(imported.Rounds);
            Assert.Single(imported.Events);
            Assert.Single(imported.Annotations);
            Assert.Equal("Alice", imported.Players[0].Name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

public class DuplicateDemoDetectionTests
{
    [Fact]
    public async Task Same_file_produces_same_hash()
    {
        var path = Path.Combine(Path.GetTempPath(), $"demo-hash-{Guid.NewGuid():N}.dem");
        await File.WriteAllBytesAsync(path, "fake-demo-content-for-hash"u8.ToArray());
        try
        {
            var hasher = new FileHashService();
            var a = await hasher.ComputeSha256Async(path);
            var b = await hasher.ComputeSha256Async(path);
            Assert.Equal(a, b);
            Assert.Equal(64, a.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class CorruptedCacheTests
{
    [Fact]
    public async Task Validate_returns_false_for_corrupt_json()
    {
        var path = Path.Combine(Path.GetTempPath(), $"corrupt-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, "{ not valid json");
        try
        {
            var store = new ProcessedMatchStore();
            Assert.False(await store.ValidateAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Validate_returns_false_for_missing_file()
    {
        var store = new ProcessedMatchStore();
        Assert.False(await store.ValidateAsync(Path.Combine(Path.GetTempPath(), "missing-roundlab.json")));
    }

    [Fact]
    public async Task Validate_propagates_cancellation()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cancelled-cache-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, "{}");
        try
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var store = new ProcessedMatchStore();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ValidateAsync(path, cts.Token));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Load_rejects_future_schema()
    {
        var path = Path.Combine(Path.GetTempPath(), $"schema-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{"schemaVersion":999,"mapName":"x","rounds":[],"events":[],"players":[]}""");
        try
        {
            var store = new ProcessedMatchStore();
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.LoadAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class ImportCancellationTests
{
    [Fact]
    public async Task Parser_respects_cancellation_token()
    {
        var services = new ServiceCollection();
        var root = Path.Combine(Path.GetTempPath(), $"rl-test-{Guid.NewGuid():N}");
        services.AddRoundLabInfrastructure(root);
        services.AddLogging();
        services.AddSingleton<ICs2DemoParser, CancellingParser>();
        RoundLab.Application.DependencyInjection.ApplicationServiceCollectionExtensions.AddRoundLabApplication(services);
        await using var sp = services.BuildServiceProvider();
        InfrastructureServiceCollectionExtensions.InitializeDatabase(sp);

        var import = sp.GetRequiredService<RoundLab.Application.Import.DemoImportService>();
        var demoPath = Path.Combine(root, "x.dem");
        Directory.CreateDirectory(root);
        await File.WriteAllBytesAsync(demoPath, [1, 2, 3, 4]);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var result = await import.ImportAsync(demoPath, cancellationToken: cts.Token);
        Assert.True(result.WasCancelled);
    }

    private sealed class CancellingParser : ICs2DemoParser
    {
        public Task<ParsedDemoResult> ParseAsync(
            string demoFilePath,
            DemoParseOptions options,
            IProgress<DemoParseProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Should have cancelled");
        }
    }
}

public class PositionStreamTests
{
    [Fact]
    public async Task Writes_and_reads_samples()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-{Guid.NewGuid():N}.rlps");
        var store = new PositionStreamStore();
        var samples = new List<PositionSample>
        {
            new()
            {
                Tick = 10,
                PlayerId = 1,
                Position = new Vector3(1, 2, 3),
                View = new ViewAngles(4, 5),
                IsAlive = true,
                Team = TeamSide.CounterTerrorist,
                Health = 99,
                Armour = 50,
                ActiveWeapon = "ak47"
            }
        };

        try
        {
            await store.WriteAsync(path, samples);
            var round = await store.ReadRoundAsync(path, 0, 100);
            Assert.Single(round);
            Assert.Equal(1, round[0].PlayerId);
            Assert.Equal("ak47", round[0].ActiveWeapon);
            Assert.Equal(TeamSide.CounterTerrorist, round[0].Team);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
