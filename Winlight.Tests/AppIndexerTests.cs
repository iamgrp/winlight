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
    public void GetApps_SameProgramTwice_KeepsTheShallowestShortcut()
    {
        var folder = CreateShortcuts("Anki.lnk", @"Anki\Anki.lnk", @"Startup\Anki.lnk");

        var result = Scan(folder, _ => new ShortcutTarget(@"C:\Anki\anki.exe", string.Empty));

        var app = Assert.Single(result.Apps);
        Assert.Equal(Path.Combine(folder, "Anki.lnk"), app.Path);
        Assert.Empty(app.Subtitle);
        Assert.Equal(2, result.DuplicatePaths.Count);
    }

    [Fact]
    public void GetApps_SameNameButDifferentPrograms_KeepsBothAndShowsTheFolder()
    {
        var folder = CreateShortcuts(@"Python 3.12\IDLE.lnk", @"Python 3.13\IDLE.lnk");

        var result = Scan(folder, path => new ShortcutTarget(path, string.Empty));

        Assert.Equal(["Python 3.12", "Python 3.13"], result.Apps.Select(app => app.Subtitle).Order());
        Assert.Empty(result.DuplicatePaths);
    }

    [Fact]
    public void GetApps_SameProgramWithDifferentArguments_KeepsBothUnlessOneHasNone()
    {
        var folder = CreateShortcuts(@"Community\Prompt.lnk", @"Build Tools\Prompt.lnk", "Discord.lnk", @"Discord Inc\Discord.lnk");

        var result = Scan(folder, path => Path.GetFileName(path) == "Prompt.lnk"
            ? new ShortcutTarget("cmd.exe", "/k " + Path.GetDirectoryName(path))
            : new ShortcutTarget("discord.exe", path.Contains("Inc") ? "--processStart" : string.Empty));

        Assert.Equal(["Discord", "Prompt", "Prompt"], result.Apps.Select(app => app.Title).Order());
    }

    [Fact]
    public void ShortcutTargetReader_ReadsTargetAndArguments()
    {
        var path = Path.Combine(TestFactory.CreateTempDirectory(), "test.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.CreateShortcut(path);
        shortcut.TargetPath = Environment.ProcessPath;
        shortcut.Arguments = "--test 1";
        shortcut.Save();

        Assert.Equal(new ShortcutTarget(Environment.ProcessPath!, "--test 1"), ShortcutTargetReader.Read(path));
        Assert.Null(ShortcutTargetReader.Read(path + ".missing"));
    }

    private static AppScanResult Scan(string folder, Func<string, ShortcutTarget?> readTarget)
        => new AppIndexer(new FakeStoreAppCatalog(), [folder], readTarget).GetApps();

    private static string CreateShortcuts(params string[] relativePaths)
    {
        var folder = TestFactory.CreateTempDirectory();
        foreach (var path in relativePaths.Select(relative => Path.Combine(folder, relative)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, string.Empty);
        }

        return folder;
    }

    [Fact]
    public void ShellStoreAppCatalog_ListsPackagedApps()
    {
        var apps = new ShellStoreAppCatalog().GetApps();

        Assert.NotNull(apps);
        Assert.All(apps, app => Assert.Contains('!', app.AppUserModelId));
    }
}
