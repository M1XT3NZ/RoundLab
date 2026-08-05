using Microsoft.EntityFrameworkCore;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Infrastructure.Persistence;

public sealed class RoundLabDbContext : DbContext
{
    public RoundLabDbContext(DbContextOptions<RoundLabDbContext> options) : base(options)
    {
    }

    public DbSet<MatchEntity> Matches => Set<MatchEntity>();
    public DbSet<AnnotationEntity> Annotations => Set<AnnotationEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MatchEntity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Sha256Hash).IsUnique();
            e.Property(x => x.DemoFileName).HasMaxLength(512);
            e.Property(x => x.MapName).HasMaxLength(128);
            e.Property(x => x.Sha256Hash).HasMaxLength(64);
            e.Property(x => x.PlayersJson).HasColumnType("TEXT");
            e.Property(x => x.RoundSummariesJson).HasColumnType("TEXT");
        });

        modelBuilder.Entity<AnnotationEntity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MatchId);
            e.Property(x => x.Title).HasMaxLength(256);
        });
    }
}

public sealed class MatchEntity
{
    public Guid Id { get; set; }
    public string MapName { get; set; } = string.Empty;
    public string DemoFileName { get; set; } = string.Empty;
    public string DemoFilePath { get; set; } = string.Empty;
    public string Sha256Hash { get; set; } = string.Empty;
    public DateTimeOffset? MatchDate { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public int TickRate { get; set; }
    public double DurationSeconds { get; set; }
    public string TerroristName { get; set; } = "Terrorists";
    public string CounterTerroristName { get; set; } = "Counter-Terrorists";
    public int TerroristScore { get; set; }
    public int CounterTerroristScore { get; set; }
    public ParseStatus Status { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ProcessedDataPath { get; set; }
    public string? PositionStreamPath { get; set; }
    public long DemoFileSizeBytes { get; set; }
    public int SchemaVersion { get; set; }
    public int RecordingKind { get; set; }
    public string? RecordingClientName { get; set; }
    public int? PovPlayerId { get; set; }
    public string PlayersJson { get; set; } = "[]";
    public string RoundSummariesJson { get; set; } = "[]";
}

public sealed class AnnotationEntity
{
    public Guid Id { get; set; }
    public Guid MatchId { get; set; }
    public int? RoundNumber { get; set; }
    public int? Tick { get; set; }
    public float? TimeSeconds { get; set; }
    public float? MapX { get; set; }
    public float? MapY { get; set; }
    public float? MapZ { get; set; }
    public int? PlayerId { get; set; }
    public long? EventId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public AnnotationCategory Category { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
