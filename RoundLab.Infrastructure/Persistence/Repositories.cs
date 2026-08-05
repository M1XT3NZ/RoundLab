using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Infrastructure.Persistence;

public sealed class MatchRepository : IMatchRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IDbContextFactory<RoundLabDbContext> _factory;

    public MatchRepository(IDbContextFactory<RoundLabDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<MatchInfo>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        // SQLite cannot ORDER BY DateTimeOffset in SQL — sort in memory.
        var entities = await db.Matches.AsNoTracking().ToListAsync(cancellationToken);
        return entities
            .OrderByDescending(m => m.ImportedAt)
            .Select(ToModel)
            .ToList();
    }

    public async Task<MatchInfo?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Matches.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        return entity is null ? null : ToModel(entity);
    }

    public async Task<MatchInfo?> GetByHashAsync(string sha256Hash, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Matches.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Sha256Hash == sha256Hash, cancellationToken);
        return entity is null ? null : ToModel(entity);
    }

    public async Task<IReadOnlyList<MatchInfo>> SearchAsync(
        string? query,
        string? mapFilter,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        IQueryable<MatchEntity> q = db.Matches.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(mapFilter))
            q = q.Where(m => m.MapName == mapFilter);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            q = q.Where(m =>
                m.DemoFileName.ToLower().Contains(term)
                || m.MapName.ToLower().Contains(term)
                || m.TerroristName.ToLower().Contains(term)
                || m.CounterTerroristName.ToLower().Contains(term)
                || m.PlayersJson.ToLower().Contains(term));
        }

        var entities = await q.ToListAsync(cancellationToken);
        return entities
            .OrderByDescending(m => m.ImportedAt)
            .Select(ToModel)
            .ToList();
    }

    public async Task UpsertAsync(MatchInfo match, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Matches.FirstOrDefaultAsync(m => m.Id == match.Id, cancellationToken);
        if (entity is null)
        {
            entity = new MatchEntity { Id = match.Id };
            db.Matches.Add(entity);
        }

        entity.MapName = match.MapName;
        entity.DemoFileName = match.DemoFileName;
        entity.DemoFilePath = match.DemoFilePath;
        entity.Sha256Hash = match.Sha256Hash;
        entity.MatchDate = match.MatchDate;
        entity.ImportedAt = match.ImportedAt;
        entity.TickRate = match.TickRate;
        entity.DurationSeconds = match.Duration.TotalSeconds;
        entity.TerroristName = match.TerroristName;
        entity.CounterTerroristName = match.CounterTerroristName;
        entity.TerroristScore = match.TerroristScore;
        entity.CounterTerroristScore = match.CounterTerroristScore;
        entity.Status = match.Status;
        entity.ErrorMessage = match.ErrorMessage;
        entity.ProcessedDataPath = match.ProcessedDataPath;
        entity.PositionStreamPath = match.PositionStreamPath;
        entity.DemoFileSizeBytes = match.DemoFileSizeBytes;
        entity.SchemaVersion = match.SchemaVersion;
        entity.RecordingKind = (int)match.RecordingKind;
        entity.RecordingClientName = match.RecordingClientName;
        entity.PovPlayerId = match.PovPlayerId;
        entity.PlayersJson = JsonSerializer.Serialize(match.Players, JsonOptions);
        entity.RoundSummariesJson = JsonSerializer.Serialize(match.RoundSummaries, JsonOptions);

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Matches.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (entity is not null)
        {
            db.Matches.Remove(entity);
            var annotations = await db.Annotations.Where(a => a.MatchId == id).ToListAsync(cancellationToken);
            db.Annotations.RemoveRange(annotations);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task UpdateStatusAsync(
        Guid id,
        ParseStatus status,
        string? errorMessage = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Matches.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (entity is null) return;
        entity.Status = status;
        entity.ErrorMessage = errorMessage;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static MatchInfo ToModel(MatchEntity e) => new()
    {
        Id = e.Id,
        MapName = e.MapName,
        DemoFileName = e.DemoFileName,
        DemoFilePath = e.DemoFilePath,
        Sha256Hash = e.Sha256Hash,
        MatchDate = e.MatchDate,
        ImportedAt = e.ImportedAt,
        TickRate = e.TickRate,
        Duration = TimeSpan.FromSeconds(e.DurationSeconds),
        TerroristName = e.TerroristName,
        CounterTerroristName = e.CounterTerroristName,
        TerroristScore = e.TerroristScore,
        CounterTerroristScore = e.CounterTerroristScore,
        Status = e.Status,
        ErrorMessage = e.ErrorMessage,
        ProcessedDataPath = e.ProcessedDataPath,
        PositionStreamPath = e.PositionStreamPath,
        DemoFileSizeBytes = e.DemoFileSizeBytes,
        SchemaVersion = e.SchemaVersion,
        RecordingKind = (DemoRecordingKind)e.RecordingKind,
        RecordingClientName = e.RecordingClientName,
        PovPlayerId = e.PovPlayerId,
        Players = JsonSerializer.Deserialize<List<PlayerInfo>>(e.PlayersJson, JsonOptions) ?? [],
        RoundSummaries = JsonSerializer.Deserialize<List<RoundSummary>>(e.RoundSummariesJson, JsonOptions) ?? []
    };
}

public sealed class AnnotationRepository : IAnnotationRepository
{
    private readonly IDbContextFactory<RoundLabDbContext> _factory;

    public AnnotationRepository(IDbContextFactory<RoundLabDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<Annotation>> GetForMatchAsync(Guid matchId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entities = await db.Annotations.AsNoTracking()
            .Where(a => a.MatchId == matchId)
            .OrderBy(a => a.Tick)
            .ToListAsync(cancellationToken);
        return entities.Select(ToModel).ToList();
    }

    public async Task UpsertAsync(Annotation annotation, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Annotations.FirstOrDefaultAsync(a => a.Id == annotation.Id, cancellationToken);
        if (entity is null)
        {
            entity = new AnnotationEntity { Id = annotation.Id };
            db.Annotations.Add(entity);
        }

        entity.MatchId = annotation.MatchId;
        entity.RoundNumber = annotation.RoundNumber;
        entity.Tick = annotation.Tick;
        entity.TimeSeconds = annotation.TimeSeconds;
        entity.MapX = annotation.MapPosition?.X;
        entity.MapY = annotation.MapPosition?.Y;
        entity.MapZ = annotation.MapPosition?.Z;
        entity.PlayerId = annotation.PlayerId;
        entity.EventId = annotation.EventId;
        entity.Title = annotation.Title;
        entity.Description = annotation.Description;
        entity.Category = annotation.Category;
        entity.CreatedAt = annotation.CreatedAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Annotations.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (entity is not null)
        {
            db.Annotations.Remove(entity);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static Annotation ToModel(AnnotationEntity e) => new()
    {
        Id = e.Id,
        MatchId = e.MatchId,
        RoundNumber = e.RoundNumber,
        Tick = e.Tick,
        TimeSeconds = e.TimeSeconds,
        MapPosition = e.MapX is float x && e.MapY is float y
            ? new Vector3(x, y, e.MapZ ?? 0)
            : null,
        PlayerId = e.PlayerId,
        EventId = e.EventId,
        Title = e.Title,
        Description = e.Description,
        Category = e.Category,
        CreatedAt = e.CreatedAt
    };
}
