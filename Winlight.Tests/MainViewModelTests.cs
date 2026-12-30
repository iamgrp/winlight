using Winlight.Services;
using Winlight.Settings;
using Xunit;

namespace Winlight.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task CompleteFirstRun_StartIndexing_SavesAndStartsIndexing()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var indexingCoordinator = new RecordingIndexingCoordinator();
        var viewModel = TestFactory.CreateViewModel(settingsStore, indexingCoordinator);

        viewModel.CompleteFirstRun(enableBackgroundIndexing: true);

        Assert.True(settingsStore.SavedSettings?.HasCompletedFirstRun);
        Assert.True(settingsStore.SavedSettings?.EnableBackgroundIndexing);
        Assert.True(await WaitUntilAsync(() => indexingCoordinator.StartCount == 1));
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
    public void SaveLauncherHotkey_SupportedGesture_PersistsGesture()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var viewModel = TestFactory.CreateViewModel(settingsStore, new RecordingIndexingCoordinator());

        viewModel.SaveLauncherHotkey("Ctrl+Space");

        Assert.Equal("Ctrl+Space", settingsStore.SavedSettings?.LauncherHotkey);
        Assert.Equal("Hotkey: Ctrl + Space", viewModel.LauncherHotkeyDisplayName);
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
    public async Task InvalidateSearch_InFlightSearchCompletes_DoesNotApplyStaleResults()
    {
        var searchIndex = new ScriptedSearchIndex();
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var viewModel = TestFactory.CreateViewModel(settingsStore, new RecordingIndexingCoordinator(), searchIndex);

        var search = viewModel.SearchAsync("alpha", "All");
        viewModel.InvalidateSearch();
        searchIndex.CompleteSearch(0, TestFactory.Result("old", "Alpha", "File"));

        Assert.False(await search);
        Assert.Empty(viewModel.Results);
    }

    [Fact]
    public async Task SearchAsync_CanceledWhileAwaitingSearch_DoesNotApplyResults()
    {
        var searchIndex = new ScriptedSearchIndex();
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var viewModel = TestFactory.CreateViewModel(settingsStore, new RecordingIndexingCoordinator(), searchIndex);
        using var cancellation = new CancellationTokenSource();

        var search = viewModel.SearchAsync("alpha", "All", cancellation.Token);
        cancellation.Cancel();
        searchIndex.CompleteSearch(0, TestFactory.Result("old", "Alpha", "File"));

        Assert.False(await search);
        Assert.Empty(viewModel.Results);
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

    [Fact]
    public async Task ExecuteAsync_UsageCannotBeRecordedYet_LaunchesImmediately()
    {
        var pendingWrite = new TaskCompletionSource();
        var searchIndex = new ScriptedSearchIndex { IncrementResult = pendingWrite.Task };
        var actions = new RecordingActionService();
        var viewModel = TestFactory.CreateViewModel(
            new InMemorySettingsStore(new WinlightSettings()), new RecordingIndexingCoordinator(), searchIndex, actions);

        var execution = viewModel.ExecuteAsync(TestFactory.Result("app", "App", "App"), revealInExplorer: false);

        Assert.Equal(["app"], actions.ExecutedIds);
        Assert.False(execution.IsCompleted);
        pendingWrite.SetException(new InvalidOperationException("index unavailable"));
        await execution;
    }

    [Theory]
    [InlineData(AdminLaunch.Opened, 1)]
    [InlineData(AdminLaunch.Declined, 0)]
    [InlineData(AdminLaunch.NotSupported, 0)]
    [InlineData(AdminLaunch.Failed, 0)]
    public async Task RunAsAdminAsync_CountsAsUsedOnlyWhenItOpened(AdminLaunch launch, int expectedUses)
    {
        var searchIndex = new ScriptedSearchIndex();
        var viewModel = TestFactory.CreateViewModel(
            new InMemorySettingsStore(new WinlightSettings()),
            new RecordingIndexingCoordinator(),
            searchIndex,
            new RecordingActionService { AdminLaunch = launch });

        Assert.Equal(launch, await viewModel.RunAsAdminAsync(TestFactory.Result("app", "App", "App")));

        Assert.Equal(expectedUses, searchIndex.IncrementedIds.Count);
    }

    [Fact]
    public async Task ToggleIndexAllDrives_WhileIndexing_SavesAndRestartsIndexing()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings { EnableBackgroundIndexing = true });
        var indexingCoordinator = new RecordingIndexingCoordinator();
        var viewModel = TestFactory.CreateViewModel(settingsStore, indexingCoordinator);

        viewModel.ToggleIndexAllDrivesCommand.Execute(null);

        Assert.True(settingsStore.SavedSettings?.IndexAllDrives);
        Assert.Equal(1, indexingCoordinator.StopCount);
        Assert.True(await WaitUntilAsync(() => indexingCoordinator.StartCount == 1));
    }

    [Fact]
    public void ActiveHotkey_FallbackInUse_IsShownWithoutReplacingTheSavedChoice()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings { LauncherHotkey = "Alt+Q" });
        var viewModel = TestFactory.CreateViewModel(settingsStore, new RecordingIndexingCoordinator());

        viewModel.ActiveHotkey = "Ctrl+Space";

        Assert.Equal("Hotkey: Ctrl + Space", viewModel.LauncherHotkeyDisplayName);
        Assert.Equal("Alt+Q", viewModel.LauncherHotkey);
        Assert.Null(settingsStore.SavedSettings);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> predicate)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline)
        {
            if (predicate())
            {
                return true;
            }

            await Task.Delay(25);
        }

        return false;
    }

    [Fact]
    public async Task SearchAsync_BlankQuery_ShowsNothing()
    {
        using var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(TestFactory.SampleResults());
        await index.IncrementUsageCountAsync("alpha-app");
        var viewModel = TestFactory.CreateViewModel(new InMemorySettingsStore(new WinlightSettings()), new RecordingIndexingCoordinator(), index);
        Assert.True(await viewModel.SearchAsync("alpha", "All"));
        Assert.NotEmpty(viewModel.Results);

        Assert.True(await viewModel.SearchAsync(" ", "All"));

        Assert.Empty(viewModel.Results);
    }

    [Fact]
    public void GetStatus_NoResults_SaysWhy()
    {
        var coordinator = new RecordingIndexingCoordinator();
        var enabled = TestFactory.CreateViewModel(
            new InMemorySettingsStore(new WinlightSettings { EnableBackgroundIndexing = true }), coordinator, new ScriptedSearchIndex());
        var disabled = TestFactory.CreateViewModel(
            new InMemorySettingsStore(new WinlightSettings { EnableBackgroundIndexing = false }), coordinator, new ScriptedSearchIndex());

        Assert.Null(enabled.GetStatus(""));
        Assert.Equal("No results for “abc”", enabled.GetStatus("abc "));
        Assert.Contains("indexing is off", disabled.GetStatus("abc"));

        coordinator.IsBusy = true;
        Assert.Contains("still indexing", enabled.GetStatus("abc"));
        Assert.Null(enabled.GetStatus(""));
    }
}
