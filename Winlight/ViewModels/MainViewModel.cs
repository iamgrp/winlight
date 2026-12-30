using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

using Serilog;

using Winlight.Infrastructure;
using Winlight.Models;
using Winlight.Services;
using Winlight.Settings;

namespace Winlight.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ISettingsStore _settingsStore;
    private readonly IStartupRegistrationService _startupRegistrationService;
    private readonly IIndexingCoordinator _indexingCoordinator;
    private readonly ISearchIndex _searchIndex;
    private readonly ISearchResultActionService _actionService;
    private readonly WinlightSettings _settings;
    private bool _runAtStartup;
    private bool _enableBackgroundIndexing;
    private bool _indexAllDrives;
    private string? _activeHotkey;
    private int _searchVersion;

    public MainViewModel(
        ISettingsStore settingsStore,
        IStartupRegistrationService startupRegistrationService,
        IIndexingCoordinator indexingCoordinator,
        ISearchIndex searchIndex,
        ILogFileService logFileService,
        ISearchResultActionService actionService,
        Action exitApplication)
    {
        _settingsStore = settingsStore;
        _startupRegistrationService = startupRegistrationService;
        _indexingCoordinator = indexingCoordinator;
        _searchIndex = searchIndex;
        _actionService = actionService;
        _settings = _settingsStore.Load();
        _runAtStartup = _settings.RunAtStartup;
        _enableBackgroundIndexing = _settings.EnableBackgroundIndexing;
        _indexAllDrives = _settings.IndexAllDrives;
        _activeHotkey = LauncherHotkey;

        ToggleStartupCommand = new RelayCommand(() => RunAtStartup = !RunAtStartup);
        ToggleIndexingCommand = new RelayCommand(() => EnableBackgroundIndexing = !EnableBackgroundIndexing);
        ToggleIndexAllDrivesCommand = new RelayCommand(() => IndexAllDrives = !IndexAllDrives);
        RebuildIndexCommand = new AsyncRelayCommand(() => _indexingCoordinator.RebuildIndexAsync(isAutomatic: false, CancellationToken.None));
        OpenLogsCommand = new RelayCommand(logFileService.OpenLogsFolder);
        ClearLogsCommand = new RelayCommand(logFileService.ClearLogs);
        ExitCommand = new RelayCommand(exitApplication);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<SearchResult> Results { get; } = [];

    public bool RunAtStartup
    {
        get => _runAtStartup;
        private set
        {
            if (_runAtStartup == value)
            {
                return;
            }

            _runAtStartup = value;
            _settings.RunAtStartup = value;
            _settingsStore.Save(_settings);
            _startupRegistrationService.SetRunAtStartup(value);
            OnPropertyChanged();
        }
    }

    public bool EnableBackgroundIndexing
    {
        get => _enableBackgroundIndexing;
        private set
        {
            if (_enableBackgroundIndexing == value)
            {
                return;
            }

            _enableBackgroundIndexing = value;
            _settings.EnableBackgroundIndexing = value;
            _settingsStore.Save(_settings);
            if (value)
            {
                _ = Task.Run(_indexingCoordinator.StartAutomaticIndexingAsync);
            }
            else
            {
                _indexingCoordinator.StopAutomaticIndexing();
            }

            OnPropertyChanged();
        }
    }

    public bool IndexAllDrives
    {
        get => _indexAllDrives;
        private set
        {
            if (_indexAllDrives == value)
            {
                return;
            }

            _indexAllDrives = value;
            _settings.IndexAllDrives = value;
            _settingsStore.Save(_settings);
            if (_enableBackgroundIndexing)
            {
                // Restarting scans the new locations and removes items outside them.
                _indexingCoordinator.StopAutomaticIndexing();
                _ = Task.Run(_indexingCoordinator.StartAutomaticIndexingAsync);
            }

            OnPropertyChanged();
        }
    }

    /// <summary>Raised on a background thread when <see cref="GetStatus"/> may have changed.</summary>
    public event Action? IndexingStateChanged
    {
        add => _indexingCoordinator.IsBusyChanged += value;
        remove => _indexingCoordinator.IsBusyChanged -= value;
    }

    /// <summary>The message to show instead of results, or null when there is nothing to explain.</summary>
    public string? GetStatus(string query)
    {
        if (Results.Count > 0 || string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        if (_indexingCoordinator.IsBusy)
        {
            return "Nothing found yet. Winlight is still indexing your files.";
        }

        return _enableBackgroundIndexing
            ? $"No results for “{query.Trim()}”"
            : $"No results for “{query.Trim()}”. Background indexing is off; turn it on in the tray settings.";
    }

    public static string AppVersion { get; } =
        "Winlight " + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? string.Empty);

    public bool ShouldShowFirstRun => !_settings.HasCompletedFirstRun;

    public string LauncherHotkey => HotkeyGesture.Normalize(_settings.LauncherHotkey).Gesture;

    /// <summary>
    /// The hotkey that works right now, which differs from the saved one while another app holds that. Null if none does.
    /// </summary>
    public string? ActiveHotkey
    {
        get => _activeHotkey;
        set
        {
            if (string.Equals(_activeHotkey, value, StringComparison.Ordinal))
            {
                return;
            }

            _activeHotkey = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LauncherHotkeyDisplayName));
        }
    }

    public string LauncherHotkeyDisplayName => "Hotkey: " + (_activeHotkey == null
        ? "unavailable"
        : HotkeyGesture.Normalize(_activeHotkey).DisplayName);

    public static IReadOnlyList<HotkeyOption> SupportedHotkeys => HotkeyGesture.SupportedOptions;

    public ICommand ToggleStartupCommand { get; }

    public ICommand ToggleIndexingCommand { get; }

    public ICommand ToggleIndexAllDrivesCommand { get; }

    public ICommand RebuildIndexCommand { get; }

    public ICommand OpenLogsCommand { get; }

    public ICommand ClearLogsCommand { get; }

    public ICommand ExitCommand { get; }

    public void Initialize()
    {
        if (_runAtStartup)
        {
            // Refreshes the entry in case the app has moved since it was written.
            _startupRegistrationService.SetRunAtStartup(true);
        }

        // Opening or upgrading a large index can take a while, so keep it off the UI thread.
        var startIndexing = _enableBackgroundIndexing;
        _ = Task.Run(async () =>
        {
            try
            {
                _indexingCoordinator.InitializeSchema();
                if (startIndexing)
                {
                    await _indexingCoordinator.StartAutomaticIndexingAsync().ConfigureAwait(false);
                }
                else
                {
                    Log.Information("Background indexing is disabled; existing index remains searchable");
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to open the search index");
            }
        });
    }

    public void CompleteFirstRun(bool enableBackgroundIndexing)
    {
        _settings.HasCompletedFirstRun = true;

        if (EnableBackgroundIndexing == enableBackgroundIndexing)
        {
            _settings.EnableBackgroundIndexing = enableBackgroundIndexing;
            _settingsStore.Save(_settings);
            return;
        }

        EnableBackgroundIndexing = enableBackgroundIndexing;
    }

    public void SaveLauncherHotkey(string gesture)
    {
        var option = HotkeyGesture.Normalize(gesture);
        ActiveHotkey = option.Gesture;
        if (string.Equals(_settings.LauncherHotkey, option.Gesture, StringComparison.Ordinal))
        {
            return;
        }

        _settings.LauncherHotkey = option.Gesture;
        _settingsStore.Save(_settings);
        OnPropertyChanged(nameof(LauncherHotkey));
    }

    /// <summary>
    /// Fills <see cref="Results"/>. Returns false if newer input took over.
    /// </summary>
    public async Task<bool> SearchAsync(string query, string filter, CancellationToken cancellationToken = default)
    {
        var searchVersion = Interlocked.Increment(ref _searchVersion);
        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            Results.Clear();
            return true;
        }

        try
        {
            var searchResults = await _searchIndex.SearchAsync(query, filter, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (searchVersion != _searchVersion)
            {
                return false;
            }

            Results.Clear();
            foreach (var result in searchResults)
            {
                Results.Add(result);
            }

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Search failed");
            Results.Clear();
            return true;
        }
    }

    /// <summary>
    /// Prevents an in-flight search from replacing results for newer input.
    /// </summary>
    public void InvalidateSearch() => Interlocked.Increment(ref _searchVersion);

    /// <summary>
    /// Opens the result immediately, then records the use. Recording may have to wait for an index write,
    /// and neither that wait nor a failure may hold up or prevent the launch.
    /// </summary>
    public async Task ExecuteAsync(SearchResult result, bool revealInExplorer)
    {
        if (revealInExplorer)
        {
            _actionService.RevealInExplorer(result);
        }
        else
        {
            _actionService.Execute(result);
        }

        await RecordUseAsync(result);
    }

    public Task<bool> CanRunAsAdminAsync(SearchResult result) => Task.Run(() => _actionService.CanRunAsAdmin(result));

    /// <summary>
    /// Finishes once the user has answered Windows' question about running the result as administrator.
    /// </summary>
    public async Task<AdminLaunch> RunAsAdminAsync(SearchResult result)
    {
        var launch = await Task.Run(() => _actionService.RunAsAdmin(result));
        if (launch == AdminLaunch.Opened)
        {
            _ = RecordUseAsync(result);
        }

        return launch;
    }

    private async Task RecordUseAsync(SearchResult result)
    {
        try
        {
            await _searchIndex.IncrementUsageCountAsync(result.Id);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to record usage");
        }
    }

    public void CopyPath(SearchResult result) => _actionService.CopyPath(result);

    public void Dispose() => _indexingCoordinator.Dispose();

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
