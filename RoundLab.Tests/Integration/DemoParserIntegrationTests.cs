using RoundLab.Application.Interfaces;
using RoundLab.DemoParser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace RoundLab.Tests.Integration;

/// <summary>
/// Optional parser integration test.
/// Place a real CS2 .dem file at TestData/sample.dem to enable.
/// The repository does not ship copyrighted demo files.
/// </summary>
public class DemoParserIntegrationTests
{
    private static string TestDemoPath =>
        Path.Combine(AppContext.BaseDirectory, "TestData", "sample.dem");

    [Fact]
    public async Task Parses_sample_demo_when_present()
    {
        if (!File.Exists(TestDemoPath))
        {
            // Skip gracefully when no demo is provided.
            return;
        }

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddDebug());
        services.AddSingleton<ICs2DemoParser, Cs2DemoParserAdapter>();
        await using var sp = services.BuildServiceProvider();

        var parser = sp.GetRequiredService<ICs2DemoParser>();
        var outDir = Path.Combine(Path.GetTempPath(), $"rl-parse-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outDir);

        try
        {
            var result = await parser.ParseAsync(TestDemoPath, new DemoParseOptions
            {
                MatchId = Guid.NewGuid(),
                OutputDirectory = outDir,
                PositionSampleRateHz = 8
            });

            Assert.False(string.IsNullOrWhiteSpace(result.Data.MapName));
            Assert.True(result.Data.TickRate > 0);
            Assert.NotEmpty(result.Data.Players);
            Assert.True(File.Exists(result.ProcessedDataPath));
            Assert.True(File.Exists(result.PositionStreamPath));
        }
        finally
        {
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, true);
        }
    }
}
