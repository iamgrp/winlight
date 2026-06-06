using Microsoft.UI.Xaml;
using Serilog;
using Winlight.Services;
using Winlight.ViewModels;

namespace Winlight;

public sealed class AppServices
{
    private readonly ISettingsStore _settingsStore;
    private readonly IStartupRegistrationService _startupRegistrationService;
    private readonly ILogFileService _logFileService;
    private readonly AppIndexer _appIndexer;
    private readonly FileIndexer _fileIndexer;

    public AppServices()
    {
        IndexManager = new IndexManager();
        _settingsStore = new JsonSettingsStore();
        _startupRegistrationService = new RegistryStartupRegistrationService();
        _logFileService = new LogFileService();
        _appIndexer = new AppIndexer();
        _fileIndexer = new FileIndexer(_settingsStore);
    }

    public IndexManager IndexManager { get; }

    public IHotkeyService CreateHotkeyService() => new HotkeyService();

    public IWindowChromeService CreateWindowChromeService() => new WindowChromeService();

    public MainViewModel CreateMainViewModel()
    {
        return new MainViewModel(
            _settingsStore,
            _startupRegistrationService,
            new IndexingCoordinator(IndexManager, _appIndexer, _fileIndexer),
            IndexManager,
            _logFileService,
            new ActionExecutor(),
            ExitApplication);
    }

    public static void ConfigureLogging()
    {
        var logService = new LogFileService();
        System.IO.Directory.CreateDirectory(logService.LogFolder);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                System.IO.Path.Combine(logService.LogFolder, "winlight-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7)
            .CreateLogger();
    }

    private static void ExitApplication()
    {
        Log.Information("Winlight exiting");
        Log.CloseAndFlush();
        Application.Current.Exit();
    }
}
