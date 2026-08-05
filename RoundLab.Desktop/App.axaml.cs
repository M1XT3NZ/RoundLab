using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using RoundLab.Application.DependencyInjection;
using RoundLab.DemoParser;
using RoundLab.Desktop.ViewModels;
using RoundLab.Desktop.Views;
using RoundLab.Infrastructure.DependencyInjection;

namespace RoundLab.Desktop;

public partial class App : Avalonia.Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var services = new ServiceCollection();
        services.AddRoundLabInfrastructure();
        services.AddRoundLabApplication();
        services.AddRoundLabDemoParser();
        services.AddSingleton<LibraryViewModel>();
        services.AddSingleton<MatchViewerViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<CalibrationViewModel>();
        services.AddSingleton<MainWindowViewModel>();

        Services = services.BuildServiceProvider();
        InfrastructureServiceCollectionExtensions.InitializeDatabase(Services);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = Services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow
            {
                DataContext = vm
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
