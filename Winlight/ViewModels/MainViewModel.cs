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

        ToggleStartupCommand = new RelayCommand(() => RunAtStartup = !RunAtStartup);
        ToggleIndexingCommand = new RelayCommand(() => EnableBackgroundIndexing = !EnableBackgroundIndexing);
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

    public bool ShouldShowFirstRun => !_settings.HasCompletedFirstRun;

    public string LauncherHotkey => HotkeyGesture.Normalize(_settings.LauncherHotkey).Gesture;

    public string LauncherHotkeyDisplayName => "Hotkey: " + HotkeyGesture.Normalize(_settings.LauncherHotkey).DisplayName;

    public static IReadOnlyList<HotkeyOption> SupportedHotkeys => HotkeyGesture.SupportedOptions;

    public ICommand ToggleStartupCommand { get; }

    public ICommand ToggleIndexingCommand { get; }

    public ICommand RebuildIndexCommand { get; }

    public ICommand OpenLogsCommand { get; }

    public ICommand ClearLogsCommand { get; }

    public ICommand ExitCommand { get; }

    public void Initialize()
    {
        _indexingCoordinator.InitializeSchema();
        if (_enableBackgroundIndexing)
        {
            _ = Task.Run(_indexingCoordinator.StartAutomaticIndexingAsync);
        }
        else
        {
            Log.Information("Background indexing is disabled; existing index remains searchable");
        }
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
        if (string.Equals(_settings.LauncherHotkey, option.Gesture, StringComparison.Ordinal))
        {
            return;
        }

        _settings.LauncherHotkey = option.Gesture;
        _settingsStore.Save(_settings);
        OnPropertyChanged(nameof(LauncherHotkey));
        OnPropertyChanged(nameof(LauncherHotkeyDisplayName));
    }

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
            Log.Error(ex, "Search failed for query: {Query}", query);
            return true;
        }
    }

    /// <summary>
    /// Prevents an in-flight search from replacing results for newer input.
    /// </summary>
    public void InvalidateSearch() => Interlocked.Increment(ref _searchVersion);

    public async Task ExecuteAsync(SearchResult result, bool revealInExplorer)
    {
        await _searchIndex.IncrementUsageCountAsync(result.Id);
        if (revealInExplorer)
        {
            _actionService.RevealInExplorer(result);
        }
        else
        {
            _actionService.Execute(result);
        }
    }

    public void CopyPath(SearchResult result) => _actionService.CopyPath(result);

    public void Dispose() => _indexingCoordinator.Dispose();

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
