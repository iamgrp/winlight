using Winlight.Models;
using Winlight.Services;
using Winlight.Settings;
using Winlight.ViewModels;

namespace Winlight.Tests;

internal static class TestFactory
{
    public static IndexManager CreateIndex()
    {
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var index = new IndexManager(Path.Combine(root, "index.db"));
        index.Initialize();
        return index;
    }

    public static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    public static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutSeconds = 10)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50);
        }

        return condition();
    }

    public static MainViewModel CreateViewModel(InMemorySettingsStore settingsStore, RecordingIndexingCoordinator indexingCoordinator)
        => CreateViewModel(settingsStore, indexingCoordinator, CreateIndex());

    public static MainViewModel CreateViewModel(
        InMemorySettingsStore settingsStore,
        RecordingIndexingCoordinator indexingCoordinator,
        ISearchIndex searchIndex,
        ISearchResultActionService? actionService = null)
    {
        return new MainViewModel(
            settingsStore,
            new NoOpStartupRegistrationService(),
            indexingCoordinator,
            searchIndex,
            new NoOpLogFileService(),
            actionService ?? new RecordingActionService(),
            () => { });
    }

    public static async Task<bool> WaitForSearchAsync(IndexManager index, string query, Predicate<SearchResult> predicate, bool expected = true)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var found = (await index.SearchAsync(query, "All")).Any(result => predicate(result));
            if (found == expected)
            {
                return true;
            }

            await Task.Delay(100);
        }

        return false;
    }

    public static IEnumerable<SearchResult> SampleResults()
    {
        yield return Result("alpha-app", "Alpha", "App");
        yield return Result("alpha-folder", "Alpha Folder", "Folder");
        yield return Result("alpha-file", "Alpha File.txt", "File");
        yield return Result("holiday-image", "Holiday Alpha.jpg", "Image");
        yield return Result("clip-video", "Alpha Clip.mp4", "Video");
    }

    public static SearchResult Result(string id, string title, string typeHint)
    {
        return ResultAtPath(id, title, typeHint, $@"C:\Test\{title}");
    }

    public static SearchResult ResultAtPath(string id, string title, string typeHint, string path)
    {
        var extension = Path.GetExtension(title);
        return new SearchResult
        {
            Id = id,
            Title = title,
            Subtitle = Path.GetDirectoryName(path) ?? @"C:\Test",
            Path = path,
            TypeHint = typeHint,
            Extension = extension,
            ParentPath = Path.GetDirectoryName(path) ?? @"C:\Test",
            LastModified = DateTime.UtcNow.Ticks
        };
    }
}

internal sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly WinlightSettings _settings;

    public InMemorySettingsStore(WinlightSettings settings)
    {
        _settings = settings;
    }

    public WinlightSettings? SavedSettings { get; private set; }

    public WinlightSettings Load() => _settings;

    public void Save(WinlightSettings settings)
    {
        SavedSettings = new WinlightSettings
        {
            RunAtStartup = settings.RunAtStartup,
            EnableBackgroundIndexing = settings.EnableBackgroundIndexing,
            IndexAllDrives = settings.IndexAllDrives,
            HasCompletedFirstRun = settings.HasCompletedFirstRun,
            UseCustomIndexedLocations = settings.UseCustomIndexedLocations,
            IndexedLocations = settings.IndexedLocations.ToList(),
            LauncherHotkey = settings.LauncherHotkey
        };
    }
}

internal sealed class NoOpStartupRegistrationService : IStartupRegistrationService
{
    public void SetRunAtStartup(bool enable)
    {
    }
}

internal sealed class RecordingIndexingCoordinator : IIndexingCoordinator
{
    public int StartCount { get; private set; }

    public int StopCount { get; private set; }

    public int RebuildCount { get; private set; }

    public bool IsBusy { get; set; }

    public event Action? IsBusyChanged;

    public void RaiseIsBusyChanged() => IsBusyChanged?.Invoke();

    public void InitializeSchema()
    {
    }

    public Task StartAutomaticIndexingAsync()
    {
        StartCount++;
        return Task.CompletedTask;
    }

    public void StopAutomaticIndexing()
    {
        StopCount++;
    }

    public Task RebuildIndexAsync(bool isAutomatic = true, CancellationToken cancellationToken = default)
    {
        RebuildCount++;
        return Task.CompletedTask;
    }

    public void Dispose()
    {
    }
}

internal sealed class ScriptedSearchIndex : ISearchIndex
{
    private readonly List<TaskCompletionSource<List<SearchResult>>> _searches = [];

    public List<string> IncrementedIds { get; } = [];

    public Task IncrementResult { get; set; } = Task.CompletedTask;

    public Task<List<SearchResult>> SearchAsync(string query, string filter = "All", CancellationToken cancellationToken = default)
    {
        var completion = new TaskCompletionSource<List<SearchResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _searches.Add(completion);
        return completion.Task;
    }

    public Task IncrementUsageCountAsync(string id)
    {
        IncrementedIds.Add(id);
        return IncrementResult;
    }

    public void CompleteNext(params SearchResult[] results)
    {
        var completion = _searches.First(completion => !completion.Task.IsCompleted);
        completion.SetResult(results.ToList());
    }

    public void CompleteSearch(int index, params SearchResult[] results)
    {
        _searches[index].SetResult(results.ToList());
    }
}

internal sealed class NoOpLogFileService : ILogFileService
{
    public string LogFolder => string.Empty;

    public void OpenLogsFolder()
    {
    }

    public void ClearLogs()
    {
    }
}

internal sealed class RecordingActionService : ISearchResultActionService
{
    public List<string> ExecutedIds { get; } = [];

    public AdminLaunch AdminLaunch { get; set; }

    public void Execute(SearchResult result) => ExecutedIds.Add(result.Id);

    public bool CanRunAsAdmin(SearchResult result) => AdminLaunch != AdminLaunch.NotSupported;

    public AdminLaunch RunAsAdmin(SearchResult result) => AdminLaunch;

    public void RevealInExplorer(SearchResult result)
    {
    }

    public void CopyPath(SearchResult result)
    {
    }
}

internal sealed class FakeStoreAppCatalog(params StoreApp[] apps) : IStoreAppCatalog
{
    public IReadOnlyList<StoreApp>? Apps { get; set; } = apps;

    public IReadOnlyList<StoreApp>? GetApps() => Apps;
}

internal sealed class FakeInstalledProgramCatalog(params InstalledProgram[] programs) : IInstalledProgramCatalog
{
    public IReadOnlyList<InstalledProgram>? GetPrograms() => programs;
}
