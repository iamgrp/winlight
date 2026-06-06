using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void CompleteFirstRun_StartIndexing_SavesAndStartsIndexing()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var indexingCoordinator = new RecordingIndexingCoordinator();
        var viewModel = TestFactory.CreateViewModel(settingsStore, indexingCoordinator);

        viewModel.CompleteFirstRun(enableBackgroundIndexing: true);

        Assert.True(settingsStore.SavedSettings?.HasCompletedFirstRun);
        Assert.True(settingsStore.SavedSettings?.EnableBackgroundIndexing);
        Assert.Equal(1, indexingCoordinator.StartCount);
    }

    [Fact]
    public void CompleteFirstRun_DeferIndexing_SavesWithoutStartingIndexing()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var indexingCoordinator = new RecordingIndexingCoordinator();
        var viewModel = TestFactory.CreateViewModel(settingsStore, indexingCoordinator);

        viewModel.CompleteFirstRun(enableBackgroundIndexing: false);

        Assert.True(settingsStore.SavedSettings?.HasCompletedFirstRun);
        Assert.False(settingsStore.SavedSettings?.EnableBackgroundIndexing);
        Assert.Equal(0, indexingCoordinator.StartCount);
    }

    [Fact]
    public async Task SaveIndexedLocations_CustomizesRootsAndRebuildsWhenIndexingEnabled()
    {
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        var child = Path.Combine(root, "Child");
        Directory.CreateDirectory(child);
        var settingsStore = new InMemorySettingsStore(new WinlightSettings
        {
            EnableBackgroundIndexing = true,
            HasCompletedFirstRun = true
        });
        var indexingCoordinator = new RecordingIndexingCoordinator();
        var viewModel = TestFactory.CreateViewModel(settingsStore, indexingCoordinator);

        await viewModel.SaveIndexedLocationsAsync(new[] { child, root, root + Path.DirectorySeparatorChar });

        Assert.True(settingsStore.SavedSettings?.UseCustomIndexedLocations);
        var savedLocation = Assert.Single(settingsStore.SavedSettings?.IndexedLocations ?? new List<string>());
        Assert.Equal(DiscoveryRoots.NormalizeRoot(root), savedLocation, ignoreCase: true);
        Assert.Equal(1, indexingCoordinator.RebuildCount);
    }

    [Fact]
    public async Task ResetIndexedLocations_RestoresDefaultRootsAndRebuildsWhenIndexingEnabled()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings
        {
            EnableBackgroundIndexing = true,
            HasCompletedFirstRun = true,
            UseCustomIndexedLocations = true,
            IndexedLocations = new List<string> { Path.GetTempPath() }
        });
        var indexingCoordinator = new RecordingIndexingCoordinator();
        var viewModel = TestFactory.CreateViewModel(settingsStore, indexingCoordinator);

        await viewModel.ResetIndexedLocationsAsync();

        Assert.False(settingsStore.SavedSettings?.UseCustomIndexedLocations);
        Assert.Empty(settingsStore.SavedSettings?.IndexedLocations ?? new List<string>());
        Assert.Equal(1, indexingCoordinator.RebuildCount);
    }

    [Fact]
    public void SaveLauncherHotkey_SupportedGesture_PersistsGesture()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var viewModel = TestFactory.CreateViewModel(settingsStore, new RecordingIndexingCoordinator());

        viewModel.SaveLauncherHotkey("Ctrl+Space");

        Assert.Equal("Ctrl+Space", settingsStore.SavedSettings?.LauncherHotkey);
    }

    [Fact]
    public void SaveLauncherHotkey_UnsupportedGesture_PersistsDefaultGesture()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings { LauncherHotkey = "Alt+Q" });
        var viewModel = TestFactory.CreateViewModel(settingsStore, new RecordingIndexingCoordinator());

        viewModel.SaveLauncherHotkey("Ctrl+Alt+Delete");

        Assert.Equal(HotkeyGesture.DefaultGesture, settingsStore.SavedSettings?.LauncherHotkey);
    }

    [Fact]
    public async Task SearchAsync_OlderSearchCompletesLast_DoesNotApplyStaleResults()
    {
        var searchIndex = new ScriptedSearchIndex();
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var viewModel = TestFactory.CreateViewModel(settingsStore, new RecordingIndexingCoordinator(), searchIndex);

        var oldSearch = viewModel.SearchAsync("alpha", "All");
        var newSearch = viewModel.SearchAsync("beta", "All");
        searchIndex.CompleteSearch(1, TestFactory.Result("new", "Beta", "File"));
        searchIndex.CompleteSearch(0, TestFactory.Result("old", "Alpha", "File"));

        Assert.False(await oldSearch);
        Assert.True(await newSearch);
        var result = Assert.Single(viewModel.Results);
        Assert.Equal("new", result.Id);
    }

    [Fact]
    public void ToggleIndexingCommand_WhenIndexingEnabled_StopsBackgroundIndexing()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings
        {
            EnableBackgroundIndexing = true,
            HasCompletedFirstRun = true
        });
        var indexingCoordinator = new RecordingIndexingCoordinator();
        var viewModel = TestFactory.CreateViewModel(settingsStore, indexingCoordinator);

        viewModel.ToggleIndexingCommand.Execute(null);

        Assert.False(settingsStore.SavedSettings?.EnableBackgroundIndexing);
        Assert.Equal(1, indexingCoordinator.StopCount);
    }
}
