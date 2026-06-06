using Winlight;
using Winlight.Models;
using Winlight.Services;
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

    public static MainViewModel CreateViewModel(InMemorySettingsStore settingsStore, RecordingIndexingCoordinator indexingCoordinator)
    {
        return new MainViewModel(
            settingsStore,
            new NoOpStartupRegistrationService(),
            indexingCoordinator,
            CreateIndex(),
            new NoOpLogFileService(),
            new NoOpSearchResultActionService(),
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

    public int RebuildCount { get; private set; }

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

internal sealed class NoOpSearchResultActionService : ISearchResultActionService
{
    public void Execute(SearchResult result)
    {
    }

    public void RevealInExplorer(SearchResult result)
    {
    }

    public void CopyPath(SearchResult result)
    {
    }
}
