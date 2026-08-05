using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RoundLab.Application.Interfaces;
using RoundLab.Infrastructure.Persistence;
using RoundLab.Infrastructure.Settings;
using RoundLab.Infrastructure.Storage;
using Serilog;
using Serilog.Extensions.Logging;

namespace RoundLab.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddRoundLabInfrastructure(
        this IServiceCollection services,
        string? storageRoot = null)
    {
        var paths = new StoragePaths(storageRoot);
        paths.EnsureCreated();
        services.AddSingleton<IStoragePaths>(paths);

        BackupDatabaseBeforeMigration(paths.DatabasePath);

        services.AddDbContextFactory<RoundLabDbContext>(options =>
            options.UseSqlite($"Data Source={paths.DatabasePath}"));

        services.AddSingleton<IMatchRepository, MatchRepository>();
        services.AddSingleton<IAnnotationRepository, AnnotationRepository>();
        services.AddSingleton<IProcessedMatchStore, ProcessedMatchStore>();
        services.AddSingleton<IPositionStreamStore, PositionStreamStore>();
        services.AddSingleton<IFileHashService, FileHashService>();
        services.AddSingleton<IAppSettings, AppSettings>();
        services.AddSingleton<IMapDefinitionProvider, MapDefinitionProvider>();

        Directory.CreateDirectory(paths.LogsDirectory);
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(
                Path.Combine(paths.LogsDirectory, "roundlab-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .CreateLogger();

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(Log.Logger, dispose: true);
        });

        return services;
    }

    public static void InitializeDatabase(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<RoundLabDbContext>>();
        using var db = factory.CreateDbContext();
        db.Database.EnsureCreated();
        EnsureMatchSchema(db);
    }

    private static void EnsureMatchSchema(RoundLabDbContext db)
    {
        // EnsureCreated does not add columns to existing DBs.
        TryExec(db, "ALTER TABLE Matches ADD COLUMN RecordingKind INTEGER NOT NULL DEFAULT 0");
        TryExec(db, "ALTER TABLE Matches ADD COLUMN RecordingClientName TEXT NULL");
        TryExec(db, "ALTER TABLE Matches ADD COLUMN PovPlayerId INTEGER NULL");
    }

    private static void TryExec(RoundLabDbContext db, string sql)
    {
        try { db.Database.ExecuteSqlRaw(sql); }
        catch { /* column already exists */ }
    }

    private static void BackupDatabaseBeforeMigration(string databasePath)
    {
        if (!File.Exists(databasePath))
            return;

        var backupDir = Path.Combine(Path.GetDirectoryName(databasePath)!, "backups");
        Directory.CreateDirectory(backupDir);
        var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var backupPath = Path.Combine(backupDir, $"roundlab-{stamp}.db");
        File.Copy(databasePath, backupPath, overwrite: false);

        // Keep last 10 backups
        foreach (var old in Directory.GetFiles(backupDir, "roundlab-*.db")
                     .OrderByDescending(f => f)
                     .Skip(10))
        {
            try { File.Delete(old); } catch { /* ignore */ }
        }
    }
}
