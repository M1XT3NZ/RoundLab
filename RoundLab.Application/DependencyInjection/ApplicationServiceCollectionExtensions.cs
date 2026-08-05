using Microsoft.Extensions.DependencyInjection;
using RoundLab.Application.Analysis;
using RoundLab.Application.Export;
using RoundLab.Application.Import;
using RoundLab.Application.Interfaces;
using RoundLab.Application.Playback;

namespace RoundLab.Application.DependencyInjection;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddRoundLabApplication(this IServiceCollection services)
    {
        services.AddSingleton<PlaybackEngine>();
        services.AddSingleton<PositionInterpolator>();
        services.AddSingleton<TradeDetectionService>();
        services.AddSingleton<OpeningDuelService>();
        services.AddSingleton<RotationTimingService>();
        services.AddSingleton<EventFilterService>();
        services.AddSingleton<KillfeedService>();
        services.AddSingleton<EconomyProjection>();
        services.AddSingleton<IRoundExportService, RoundExportService>();
        services.AddSingleton<IDemoFileOpener, DemoFileOpener>();
        services.AddSingleton<DemoImportService>();
        return services;
    }
}
