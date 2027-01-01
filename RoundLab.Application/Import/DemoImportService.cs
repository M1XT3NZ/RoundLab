using Microsoft.Extensions.Logging;
using RoundLab.Application.Analysis;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Import;

public sealed class DemoImportService
{
    private readonly ICs2DemoParser _parser;
    private readonly IMatchRepository _matches;
    private readonly IFileHashService _hashService;
    private readonly IAppSettings _settings;
    private readonly IStoragePaths _paths;
    private readonly IProcessedMatchStore _processedStore;
    private readonly IDemoFileOpener _demoOpener;
    private readonly TradeDetectionService _tradeDetection = new();
    private readonly OpeningDuelService _openingDuels = new();
    private readonly ILogger<DemoImportService> _logger;

    public DemoImportService(
        ICs2DemoParser parser,
        IMatchRepository matches,
        IFileHashService hashService,
        IAppSettings settings,
        IStoragePaths paths,
        IProcessedMatchStore processedStore,
        IDemoFileOpener demoOpener,
        ILogger<DemoImportService> logger)
    {
        _parser = parser;
        _matches = matches;
        _hashService = hashService;
        _settings = settings;
        _paths = paths;
        _processedStore = processedStore;
        _demoOpener = demoOpener;
        _logger = logger;
    }

    public async Task<ImportResult> ImportAsync(
        string demoFilePath,
        IProgress<DemoParseProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(demoFilePath))
            return ImportResult.Failed("Demo file does not exist.");

        if (!DemoFileOpener.IsSupportedDemoPath(demoFilePath))
            return ImportResult.Failed("Only .dem, .dem.bz2, or .bz2 demo files are supported.");

        progress?.Report(new DemoParseProgress { Fraction = 0.02, Stage = "Hashing demo" });

        string hash;
        try
        {
            hash = await _hashService.ComputeSha256Async(demoFilePath, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return ImportResult.Cancelled();
        }

        MatchInfo? existing;
        try
        {
            existing = await _matches.GetByHashAsync(hash, cancellationToken);
            if (existing is { Status: ParseStatus.Completed, ProcessedDataPath: not null }
                && File.Exists(existing.ProcessedDataPath)
                && await _processedStore.ValidateAsync(existing.ProcessedDataPath, cancellationToken))
            {
                _logger.LogInformation("Reusing previously imported match {MatchId} for hash {Hash}", existing.Id, hash);
                return ImportResult.Duplicate(existing);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ImportResult.Cancelled();
        }

        var matchId = existing?.Id ?? Guid.NewGuid();
        var matchDir = _paths.MatchDirectory(matchId);
        Directory.CreateDirectory(matchDir);

        var match = existing ?? new MatchInfo
        {
            Id = matchId,
            DemoFileName = Path.GetFileName(demoFilePath),
            DemoFilePath = Path.GetFullPath(demoFilePath),
            Sha256Hash = hash,
            DemoFileSizeBytes = new FileInfo(demoFilePath).Length,
            Status = ParseStatus.Parsing
        };

        match.Status = ParseStatus.Parsing;
        match.ErrorMessage = null;
        match.Sha256Hash = hash;
        match.DemoFilePath = Path.GetFullPath(demoFilePath);
        match.DemoFileName = Path.GetFileName(demoFilePath);
        await _matches.UpsertAsync(match, cancellationToken);

        try
        {
            await using var opened = await _demoOpener.OpenAsync(
                demoFilePath,
                matchDir,
                progress,
                cancellationToken);

            if (opened.WasDecompressed)
            {
                progress?.Report(new DemoParseProgress
                {
                    Fraction = 0.05,
                    Stage = $"Decompressed {opened.Compression} demo",
                    Detail = Path.GetFileName(demoFilePath)
                });
            }

            var options = new DemoParseOptions
            {
                MatchId = matchId,
                OutputDirectory = matchDir,
                PositionSampleRateHz = _settings.PositionSampleRateHz
            };

            var parsed = await _parser.ParseAsync(opened.ParsePath, options, progress, cancellationToken);

            _tradeDetection.ApplyTradeFlags(
                parsed.Data.Events,
                _settings.TradeWindowSeconds,
                parsed.Data.TickRate);
            _openingDuels.MarkOpeningKills(parsed.Data.Events, parsed.Data.Rounds);

            await _processedStore.SaveAsync(parsed.Data, parsed.ProcessedDataPath, cancellationToken);

            match.MapName = parsed.Data.MapName;
            match.MatchDate = parsed.Data.MatchDate;
            match.TickRate = parsed.Data.TickRate;
            match.Duration = parsed.Data.Duration;
            match.TerroristName = parsed.Data.TerroristName;
            match.CounterTerroristName = parsed.Data.CounterTerroristName;
            match.TerroristScore = parsed.Data.TerroristScore;
            match.CounterTerroristScore = parsed.Data.CounterTerroristScore;
            match.Players = parsed.Data.Players;
            match.RoundSummaries = parsed.Data.Rounds.Select(r => new RoundSummary
            {
                RoundNumber = r.RoundNumber,
                Winner = r.Winner,
                WinReason = r.WinReason,
                BombSite = r.BombSite,
                StartTick = r.StartTick,
                FreezeEndTick = r.FreezeEndTick,
                EndTick = r.EndTick,
                TerroristEquipValue = r.TerroristEquipValue,
                CounterTerroristEquipValue = r.CounterTerroristEquipValue
            }).ToList();
            match.ProcessedDataPath = parsed.ProcessedDataPath;
            match.PositionStreamPath = parsed.PositionStreamPath;
            match.Status = ParseStatus.Completed;
            match.SchemaVersion = parsed.Data.SchemaVersion;
            match.RecordingKind = parsed.Data.RecordingKind;
            match.RecordingClientName = parsed.Data.RecordingClientName;
            match.PovPlayerId = parsed.Data.PovPlayerId;
            match.ImportedAt = DateTimeOffset.UtcNow;
            await _matches.UpsertAsync(match, cancellationToken);

            progress?.Report(new DemoParseProgress { Fraction = 1, Stage = "Complete" });
            return ImportResult.Success(match);
        }
        catch (OperationCanceledException)
        {
            await CleanupFailedImportAsync(match, matchDir, ParseStatus.Cancelled, "Import cancelled.");
            return ImportResult.Cancelled();
        }
        catch (UnsupportedDemoFormatException ex)
        {
            _logger.LogError(ex, "Unsupported demo format for {Path}", demoFilePath);
            const string userMessage =
                "This demo uses a newer CS2 format that the installed parser does not support yet.";
            await CleanupFailedImportAsync(match, matchDir, ParseStatus.Failed, userMessage);
            return ImportResult.Failed(userMessage);
        }
        catch (InvalidDataException ex)
        {
            _logger.LogError(ex, "Invalid demo data for {Path}", demoFilePath);
            await CleanupFailedImportAsync(match, matchDir, ParseStatus.Failed, ex.Message);
            return ImportResult.Failed(ex.Message);
        }
        catch (Exception ex) when (ex.Message.Contains("PBDEMS2", StringComparison.OrdinalIgnoreCase)
                                   || ex.Message.Contains("demo magic", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError(ex, "Demo magic mismatch for {Path}", demoFilePath);
            var message =
                "This file is not a readable CS2 demo. If it is compressed (.bz2), RoundLab will decompress it automatically — check that the archive contains a valid .dem.";
            await CleanupFailedImportAsync(match, matchDir, ParseStatus.Failed, message);
            return ImportResult.Failed(message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to import demo {Path}", demoFilePath);
            await CleanupFailedImportAsync(match, matchDir, ParseStatus.Failed, ex.Message);
            return ImportResult.Failed(ex.Message);
        }
    }

    public async Task RemoveMatchAsync(Guid matchId, bool deleteOriginalDemo, CancellationToken cancellationToken = default)
    {
        var match = await _matches.GetByIdAsync(matchId, cancellationToken);
        if (match is null) return;

        var dir = _paths.MatchDirectory(matchId);
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);

        if (deleteOriginalDemo && File.Exists(match.DemoFilePath))
            File.Delete(match.DemoFilePath);

        await _matches.DeleteAsync(matchId, cancellationToken);
    }

    private async Task CleanupFailedImportAsync(MatchInfo match, string matchDir, ParseStatus status, string message)
    {
        try
        {
            if (Directory.Exists(matchDir))
                Directory.Delete(matchDir, recursive: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to clean up match directory {Dir}", matchDir);
        }

        match.Status = status;
        match.ErrorMessage = message;
        match.ProcessedDataPath = null;
        match.PositionStreamPath = null;
        await _matches.UpsertAsync(match);
    }
}

public sealed class ImportResult
{
    public bool Succeeded { get; init; }
    public bool WasDuplicate { get; init; }
    public bool WasCancelled { get; init; }
    public string? ErrorMessage { get; init; }
    public MatchInfo? Match { get; init; }

    public static ImportResult Success(MatchInfo match) => new() { Succeeded = true, Match = match };
    public static ImportResult Duplicate(MatchInfo match) => new() { Succeeded = true, WasDuplicate = true, Match = match };
    public static ImportResult Failed(string message) => new() { ErrorMessage = message };
    public static ImportResult Cancelled() => new() { WasCancelled = true, ErrorMessage = "Import cancelled." };
}
