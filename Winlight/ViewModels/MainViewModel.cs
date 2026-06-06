using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Serilog;
using Winlight.Infrastructure;
using Winlight.Models;
using Winlight.Services;

namespace Winlight.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ISettingsStore _settingsStore;
    private readonly IStartupRegistrationService _startupRegistrationService;
    private readonly IIndexingCoordinator _indexingCoordinator;
    private readonly IndexManager _indexManager;
    private readonly ILogFileService _logFileService;
    private readonly ISearchResultActionService _actionService;
    private readonly Action _exitApplication;
    private WinlightSettings _settings;
    private bool _runAtStartup;
    private bool _enableBackgroundIndexing;
    private int _searchVersion;

    public MainViewModel(
        ISettingsStore settingsStore,
        IStartupRegistrationService startupRegistrationService,
        IIndexingCoordinator indexingCoordinator,
        IndexManager indexManager,
        ILogFileService logFileService,
        ISearchResultActionService actionService,
        Action exitApplication)
    {
        _settingsStore = settingsStore;
        _startupRegistrationService = startupRegistrationService;
        _indexingCoordinator = indexingCoordinator;
        _indexManager = indexManager;
        _logFileService = logFileService;
        _actionService = actionService;
        _exitApplication = exitApplication;
        _settings = _settingsStore.Load();
        _runAtStartup = _settings.RunAtStartup;
        _enableBackgroundIndexing = _settings.EnableBackgroundIndexing;

        ToggleStartupCommand = new RelayCommand(() => RunAtStartup = !RunAtStartup);
        ToggleIndexingCommand = new RelayCommand(() => EnableBackgroundIndexing = !EnableBackgroundIndexing);
        RebuildIndexCommand = new AsyncRelayCommand(() => _indexingCoordinator.RebuildIndexAsync(isAutomatic: false, CancellationToken.None));
        OpenLogsCommand = new RelayCommand(_logFileService.OpenLogsFolder);
        ClearLogsCommand = new RelayCommand(_logFileService.ClearLogs);
        ExitCommand = new RelayCommand(_exitApplication);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<SearchResult> Results { get; } = new();

    public bool RunAtStartup
    {
        get => _runAtStartup;
        set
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
        set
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
                _ = _indexingCoordinator.StartAutomaticIndexingAsync();
            }
            else
            {
                _indexingCoordinator.StopAutomaticIndexing();
            }

            OnPropertyChanged();
        }
    }

    public bool ShouldShowFirstRun => !_settings.HasCompletedFirstRun;

    public bool UsesCustomIndexedLocations => _settings.UseCustomIndexedLocations;

    public string LauncherHotkey => HotkeyGesture.Normalize(_settings.LauncherHotkey).Gesture;

    public IReadOnlyList<HotkeyOption> SupportedHotkeys => HotkeyGesture.SupportedOptions;

    public IReadOnlyList<string> GetIndexedLocations()
    {
        return DiscoveryRoots.GetConfiguredRoots(_settings);
    }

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
            _ = _indexingCoordinator.StartAutomaticIndexingAsync();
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

    public async Task SaveIndexedLocationsAsync(IEnumerable<string> locations)
    {
        _settings.UseCustomIndexedLocations = true;
        _settings.IndexedLocations = DiscoveryRoots.NormalizeAndDeduplicate(locations).ToList();
        _settingsStore.Save(_settings);

        if (_enableBackgroundIndexing)
        {
            await _indexingCoordinator.RebuildIndexAsync(isAutomatic: false, CancellationToken.None);
        }
    }

    public async Task ResetIndexedLocationsAsync()
    {
        _settings.UseCustomIndexedLocations = false;
        _settings.IndexedLocations.Clear();
        _settingsStore.Save(_settings);

        if (_enableBackgroundIndexing)
        {
            await _indexingCoordinator.RebuildIndexAsync(isAutomatic: false, CancellationToken.None);
        }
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
    }

    public async Task<bool> SearchAsync(string query, string filter)
    {
        var searchVersion = Interlocked.Increment(ref _searchVersion);
        Results.Clear();
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        try
        {
            var searchResults = await _indexManager.SearchAsync(query, filter);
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
        catch (Exception ex)
        {
            Log.Error(ex, "Search failed for query: {Query}", query);
            return true;
        }
    }

    public async Task ExecuteAsync(SearchResult result, bool revealInExplorer)
    {
        await _indexManager.IncrementUsageCountAsync(result.Id);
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
