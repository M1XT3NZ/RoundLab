using System.Text.Json;
using System.Text.Json.Serialization;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Export;

public sealed class RoundExportService : IRoundExportService
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task ExportRoundAsync(
        ProcessedMatchData match,
        int roundNumber,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        var round = match.Rounds.FirstOrDefault(r => r.RoundNumber == roundNumber)
                    ?? throw new InvalidOperationException($"Round {roundNumber} not found.");

        var package = new RoundLabPackage
        {
            Format = "roundlab",
            FormatVersion = 1,
            ExportedAt = DateTimeOffset.UtcNow,
            MatchId = match.MatchId,
            MapName = match.MapName,
            DemoFileName = match.DemoFileName,
            TickRate = match.TickRate,
            TerroristName = match.TerroristName,
            CounterTerroristName = match.CounterTerroristName,
            Players = match.Players,
            Round = round,
            Events = match.Events.Where(e => e.RoundNumber == roundNumber).ToList(),
            Annotations = match.Annotations
                .Where(a => a.RoundNumber == roundNumber || (a.RoundNumber is null && a.Tick is int t
                    && t >= round.StartTick && t <= round.EndTick))
                .ToList()
        };

        var json = JsonSerializer.Serialize(package, JsonOptions);
        await File.WriteAllTextAsync(outputPath, json, cancellationToken);
    }

    public async Task<ProcessedMatchData> ImportPackageAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(packagePath);
        var package = await JsonSerializer.DeserializeAsync<RoundLabPackage>(stream, JsonOptions, cancellationToken)
                      ?? throw new InvalidOperationException("Invalid .roundlab package.");

        if (!string.Equals(package.Format, "roundlab", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Not a RoundLab package.");

        return new ProcessedMatchData
        {
            SchemaVersion = ProcessedMatchData.CurrentSchemaVersion,
            MatchId = package.MatchId == Guid.Empty ? Guid.NewGuid() : package.MatchId,
            MapName = package.MapName,
            DemoFileName = package.DemoFileName,
            TickRate = package.TickRate,
            TerroristName = package.TerroristName,
            CounterTerroristName = package.CounterTerroristName,
            Players = package.Players,
            Rounds = package.Round is null ? [] : [package.Round],
            Events = package.Events,
            Annotations = package.Annotations
        };
    }
}

public sealed class RoundLabPackage
{
    public string Format { get; set; } = "roundlab";
    public int FormatVersion { get; set; } = 1;
    public DateTimeOffset ExportedAt { get; set; }
    public Guid MatchId { get; set; }
    public string MapName { get; set; } = string.Empty;
    public string DemoFileName { get; set; } = string.Empty;
    public int TickRate { get; set; }
    public string TerroristName { get; set; } = "Terrorists";
    public string CounterTerroristName { get; set; } = "Counter-Terrorists";
    public List<PlayerInfo> Players { get; set; } = [];
    public RoundData? Round { get; set; }
    public List<DemoEvent> Events { get; set; } = [];
    public List<Annotation> Annotations { get; set; } = [];
}

public static class AnnotationSerializer
{
    public static string Serialize(Annotation annotation) =>
        JsonSerializer.Serialize(annotation, RoundExportService.JsonOptions);

    public static Annotation Deserialize(string json) =>
        JsonSerializer.Deserialize<Annotation>(json, RoundExportService.JsonOptions)
        ?? throw new InvalidOperationException("Invalid annotation JSON.");

    public static string SerializeList(IEnumerable<Annotation> annotations) =>
        JsonSerializer.Serialize(annotations.ToList(), RoundExportService.JsonOptions);

    public static List<Annotation> DeserializeList(string json) =>
        JsonSerializer.Deserialize<List<Annotation>>(json, RoundExportService.JsonOptions) ?? [];
}
