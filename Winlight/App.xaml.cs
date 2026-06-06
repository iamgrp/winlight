using Microsoft.UI.Xaml;
using Serilog;

namespace Winlight;

public partial class App : Application
{
    private readonly AppServices _services;
    private Window? _window;

    public App()
    {
        AppServices.ConfigureLogging();
        InitializeComponent();
        _services = new AppServices();
        Log.Information("Winlight started");
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        _window = new MainWindow(
            _services.CreateMainViewModel(),
            _services.CreateHotkeyService(),
            _services.CreateWindowChromeService());
        _window.Activate();
    }
}
