using RoundLab.Domain.Models;

namespace RoundLab.Application.Interfaces;

public interface ICs2DemoParser
{
    Task<ParsedDemoResult> ParseAsync(
        string demoFilePath,
        DemoParseOptions options,
        IProgress<DemoParseProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed class DemoParseOptions
{
    public int PositionSampleRateHz { get; set; } = 16;
    public string OutputDirectory { get; set; } = string.Empty;
    public Guid MatchId { get; set; } = Guid.NewGuid();
}

public sealed class DemoParseProgress
{
    public double Fraction { get; init; }
    public string Stage { get; init; } = string.Empty;
    public string? Detail { get; init; }
    public TimeSpan Elapsed { get; init; }
}

public sealed class ParsedDemoResult
{
    public ProcessedMatchData Data { get; init; } = new();
    public string PositionStreamPath { get; init; } = string.Empty;
    public string ProcessedDataPath { get; init; } = string.Empty;
}

public sealed class UnsupportedDemoFormatException : Exception
{
    public UnsupportedDemoFormatException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
