using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class AppIndexerTests
{
    [Fact]
    public async Task GetApps_CombinesShortcutsWithStoreAppsThatHaveNone()
    {
        var folder = TestFactory.CreateTempDirectory();
        await File.WriteAllTextAsync(Path.Combine(folder, "Terminal.lnk"), string.Empty);
        var catalog = new FakeStoreAppCatalog(new StoreApp("Terminal", "Terminal!App"), new StoreApp("Calculator", "Calculator!App"));

        var result = new AppIndexer(catalog, [folder]).GetApps();

        Assert.True(result.IsComplete);
        Assert.Equal(["Calculator", "Terminal"], result.Apps.Select(app => app.Title).Order());
        Assert.Equal(@"shell:AppsFolder\Calculator!App", result.Apps.Single(app => app.Title == "Calculator").Path);
    }

    [Fact]
    public void ShellStoreAppCatalog_ListsPackagedApps()
    {
        var apps = new ShellStoreAppCatalog().GetApps();

        Assert.NotNull(apps);
        Assert.All(apps, app => Assert.Contains('!', app.AppUserModelId));
    }
}
