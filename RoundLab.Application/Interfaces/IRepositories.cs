using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Interfaces;

public interface IMatchRepository
{
    Task<IReadOnlyList<MatchInfo>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<MatchInfo?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<MatchInfo?> GetByHashAsync(string sha256Hash, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchInfo>> SearchAsync(string? query, string? mapFilter, CancellationToken cancellationToken = default);
    Task UpsertAsync(MatchInfo match, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task UpdateStatusAsync(Guid id, ParseStatus status, string? errorMessage = null, CancellationToken cancellationToken = default);
}

public interface IProcessedMatchStore
{
    Task SaveAsync(ProcessedMatchData data, string path, CancellationToken cancellationToken = default);
    Task<ProcessedMatchData> LoadAsync(string path, CancellationToken cancellationToken = default);
    Task<bool> ValidateAsync(string path, CancellationToken cancellationToken = default);
}

public interface IPositionStreamStore
{
    Task WriteAsync(string path, IEnumerable<PositionSample> samples, CancellationToken cancellationToken = default);
    Task AppendAsync(string path, IReadOnlyList<PositionSample> samples, CancellationToken cancellationToken = default);
    IAsyncEnumerable<PositionSample> ReadAsync(string path, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PositionSample>> ReadRoundAsync(string path, int startTick, int endTick, CancellationToken cancellationToken = default);
}

public interface IFileHashService
{
    Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default);
}

public interface IAppSettings
{
    string Cs2InstallPath { get; set; }
    string MapImagesPath { get; set; }
    string StoragePath { get; set; }
    int PositionSampleRateHz { get; set; }
    double TradeWindowSeconds { get; set; }
    double DefaultPlaybackSpeed { get; set; }
    bool PauseOnImportantEvents { get; set; }
    string Theme { get; set; }
    void Save();
    void Load();
}

public interface IMapDefinitionProvider
{
    Task<IReadOnlyList<Domain.Maps.MapDefinition>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Domain.Maps.MapDefinition?> GetByMapNameAsync(string mapName, CancellationToken cancellationToken = default);
    Task SaveAsync(Domain.Maps.MapDefinition definition, CancellationToken cancellationToken = default);
    string ResolveImagePath(Domain.Maps.MapDefinition definition);
    string? ResolveIconPath(string mapName);
}

public interface IAnnotationRepository
{
    Task<IReadOnlyList<Annotation>> GetForMatchAsync(Guid matchId, CancellationToken cancellationToken = default);
    Task UpsertAsync(Annotation annotation, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IRoundExportService
{
    Task ExportRoundAsync(ProcessedMatchData match, int roundNumber, string outputPath, CancellationToken cancellationToken = default);
    Task<ProcessedMatchData> ImportPackageAsync(string packagePath, CancellationToken cancellationToken = default);
}

public interface IStoragePaths
{
    string Root { get; }
    string DatabasePath { get; }
    string MatchesDirectory { get; }
    string MapsDirectory { get; }
    string LogsDirectory { get; }
    string MatchDirectory(Guid matchId);
    void EnsureCreated();
}
