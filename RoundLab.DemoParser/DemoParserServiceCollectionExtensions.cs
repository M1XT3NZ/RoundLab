using Microsoft.Extensions.DependencyInjection;
using RoundLab.Application.Interfaces;

namespace RoundLab.DemoParser;

public static class DemoParserServiceCollectionExtensions
{
    public static IServiceCollection AddRoundLabDemoParser(this IServiceCollection services)
    {
        services.AddSingleton<ICs2DemoParser, Cs2DemoParserAdapter>();
        return services;
    }
}
