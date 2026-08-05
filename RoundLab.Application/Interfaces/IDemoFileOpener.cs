namespace RoundLab.Application.Interfaces;

/// <summary>
/// Opens a demo file for parsing, transparently decompressing common wrappers
/// (bzip2 / gzip) into a temporary seekable .dem when needed.
/// </summary>
public interface IDemoFileOpener
{
    Task<OpenedDemoFile> OpenAsync(
        string path,
        string? workingDirectory = null,
        IProgress<DemoParseProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed class OpenedDemoFile : IAsyncDisposable, IDisposable
{
    public required string ParsePath { get; init; }
    public required string OriginalPath { get; init; }
    public bool WasDecompressed { get; init; }
    public string Compression { get; init; } = "none";
    internal string? TemporaryPath { get; init; }

    public void Dispose()
    {
        TryDeleteTemp();
    }

    public ValueTask DisposeAsync()
    {
        TryDeleteTemp();
        return ValueTask.CompletedTask;
    }

    private void TryDeleteTemp()
    {
        if (TemporaryPath is null) return;
        try
        {
            if (File.Exists(TemporaryPath))
                File.Delete(TemporaryPath);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
