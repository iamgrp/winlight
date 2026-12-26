using Winlight.Services;
using Winlight.Settings;
using Xunit;

namespace Winlight.Tests;

public sealed class IndexingCoordinatorTests
{
    [Fact]
    public async Task RebuildIndexAsync_IndexesAppsAndRootsAndRemovesEverythingElse()
    {
        var root = TestFactory.CreateTempDirectory();
        var outside = Path.Combine(TestFactory.CreateTempDirectory(), "outside-alpha.txt");
        await File.WriteAllTextAsync(Path.Combine(root, "inside-alpha.txt"), string.Empty);
        await File.WriteAllTextAsync(outside, string.Empty);
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(
        [
            IndexedItemFactory.Create(outside)!,
            IndexedItemFactory.CreateStoreApp("Uninstalled Alpha", "Gone!App"),
            IndexedItemFactory.CreateInstalledProgram("Unregistered Alpha", Environment.ProcessPath!)
        ]);
        using var coordinator = CreateCoordinator(index, root, new FakeStoreAppCatalog(new StoreApp("Calculator Alpha", "Calculator!App")));

        await coordinator.RebuildIndexAsync(isAutomatic: false);

        var titles = (await index.SearchAsync("alpha")).Select(result => result.Title).Order();
        Assert.Equal(["Calculator Alpha", "inside-alpha.txt"], titles);
    }

    [Fact]
    public async Task RebuildIndexAsync_StoreAppsUnavailable_KeepsKnownStoreApps()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync([IndexedItemFactory.CreateStoreApp("Calculator", "Calculator!App")]);
        using var coordinator = CreateCoordinator(index, TestFactory.CreateTempDirectory(), new FakeStoreAppCatalog { Apps = null });

        await coordinator.RebuildIndexAsync(isAutomatic: false);

        Assert.Single(await index.SearchAsync("calculator"));
    }

    [Fact]
    public async Task AutomaticIndexing_PicksUpNewFilesAndShortcutsUntilStopped()
    {
        var root = TestFactory.CreateTempDirectory();
        var shortcuts = TestFactory.CreateTempDirectory();
        var index = TestFactory.CreateIndex();
        using var coordinator = CreateCoordinator(index, root, new FakeStoreAppCatalog(), shortcuts);
        await coordinator.StartAutomaticIndexingAsync();

        await File.WriteAllTextAsync(Path.Combine(root, "later-file.txt"), string.Empty);
        await File.WriteAllTextAsync(Path.Combine(shortcuts, "Later App.lnk"), string.Empty);

        Assert.True(await TestFactory.WaitForSearchAsync(index, "later file", result => result.Title == "later-file.txt"));
        Assert.True(await TestFactory.WaitForSearchAsync(index, "later app", result => result.TypeHint == "App"));

        coordinator.StopAutomaticIndexing();
        await File.WriteAllTextAsync(Path.Combine(root, "ignored.txt"), string.Empty);
        await Task.Delay(1_500);
        Assert.Empty(await index.SearchAsync("ignored"));
    }

    [Fact]
    public void GetReconciliationDelay_RecentScan_WaitsOutTheMinimumInterval()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(TimeSpan.FromMinutes(9), IndexingCoordinator.GetReconciliationDelay(now, now.AddMinutes(-1)));
        Assert.Equal(TimeSpan.FromSeconds(30), IndexingCoordinator.GetReconciliationDelay(now, now.AddHours(-1)));
        Assert.Equal(TimeSpan.FromSeconds(30), IndexingCoordinator.GetReconciliationDelay(now, lastScanFinished: null));
    }

    private static IndexingCoordinator CreateCoordinator(
        IndexManager index,
        string root,
        IStoreAppCatalog storeApps,
        string? shortcutFolder = null)
        => new(
            index,
            new AppIndexer(
                storeApps,
                [shortcutFolder ?? TestFactory.CreateTempDirectory()],
                installedProgramCatalog: new FakeInstalledProgramCatalog()),
            new FileIndexer(roots: [root]));

    [Fact]
    public async Task RebuildIndexAsync_ReportsBusyUntilTheScanEnds()
    {
        using var index = TestFactory.CreateIndex();
        var settings = new InMemorySettingsStore(new WinlightSettings());
        using var coordinator = new IndexingCoordinator(
            index,
            new AppIndexer(new FakeStoreAppCatalog(), [], installedProgramCatalog: new FakeInstalledProgramCatalog()),
            new FileIndexer(settings, [TestFactory.CreateTempDirectory()]));
        var states = new List<bool>();
        coordinator.IsBusyChanged += () => states.Add(coordinator.IsBusy);

        await coordinator.RebuildIndexAsync(isAutomatic: false);

        Assert.Equal([true, false], states);
    }

    [Fact]
    public async Task RebuildIndexAsync_RemovesDuplicateShortcutsThatWereIndexedBefore()
    {
        using var index = TestFactory.CreateIndex();
        var folder = TestFactory.CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(folder, "Anki"));
        await File.WriteAllTextAsync(Path.Combine(folder, "Anki.lnk"), string.Empty);
        var duplicate = Path.Combine(folder, "Anki", "Anki.lnk");
        await File.WriteAllTextAsync(duplicate, string.Empty);
        await index.InsertOrUpdateAsync([IndexedItemFactory.CreateAppShortcut(duplicate)!]);
        var apps = new AppIndexer(new FakeStoreAppCatalog(), [folder], _ => new ShortcutTarget("anki.exe", string.Empty), new FakeInstalledProgramCatalog());
        using var coordinator = new IndexingCoordinator(
            index, apps, new FileIndexer(new InMemorySettingsStore(new WinlightSettings()), [TestFactory.CreateTempDirectory()]));

        await coordinator.RebuildIndexAsync(isAutomatic: false);

        Assert.Equal(Path.Combine(folder, "Anki.lnk"), Assert.Single(await index.SearchAsync("anki")).Path);
    }
}
