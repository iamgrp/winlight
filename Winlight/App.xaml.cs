using Microsoft.UI.Xaml;
using Serilog;

namespace Winlight;

public partial class App : Application
{
    private readonly SingleInstanceGuard _instance;
    private readonly AppServices _services;
    private readonly bool _startHidden;
    private MainWindow? _window;

    internal App(SingleInstanceGuard instance, bool startHidden)
    {
        _instance = instance;
        _startHidden = startHidden;
        AppServices.ConfigureLogging();
        RegisterExceptionLogging();
        InitializeComponent();
        _services = new AppServices();
        Log.Information("Winlight started");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new MainWindow(
            _services.CreateMainViewModel(ExitApplication),
            _services.CreateHotkeyService(),
            _services.CreateWindowChromeService(),
            _startHidden);
        window.Closed += (_, _) => ShutDown();
        window.Activate();
        _window = window;
        _instance.OnShowRequested(() => window.DispatcherQueue.TryEnqueue(window.ShowLauncher));
    }

    private void ExitApplication() => _window?.Close();

    private void ShutDown()
    {
        Log.Information("Winlight exiting");
        _services.Dispose();
        Log.CloseAndFlush();
        Exit();
    }

    private void RegisterExceptionLogging()
    {
        UnhandledException += (_, e) =>
        {
            Log.Fatal(e.Exception, "Unhandled UI exception: {Message}", e.Message);

            // One failed action should not take a background app down, but a failed start has nothing to keep running.
            e.Handled = _window != null;
            if (!e.Handled)
            {
                Log.CloseAndFlush();
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception");
            Log.CloseAndFlush();
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };
    }
}
