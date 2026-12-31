using Microsoft.Win32;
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

        var result = new AppIndexer(catalog, [folder], installedProgramCatalog: new FakeInstalledProgramCatalog()).GetApps();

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
        => new AppIndexer(new FakeStoreAppCatalog(), [folder], readTarget, new FakeInstalledProgramCatalog()).GetApps();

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
    public void GetApps_AddsProgramsThatNothingElseOpens()
    {
        var folder = CreateShortcuts("Editor.lnk");
        var startMenu = new FakeStoreAppCatalog(new StoreApp("Docker Desktop", "Docker.Settings", @"C:\Docker\Docker Desktop.exe"));
        var installed = new FakeInstalledProgramCatalog(
            new InstalledProgram("Text Editor", @"C:\Editor\editor.exe"),
            new InstalledProgram("Docker", @"c:\docker\docker desktop.exe"),
            new InstalledProgram("Visual Studio Code", @"C:\VS Code\Code.exe"));

        var result = new AppIndexer(startMenu, [folder], _ => new ShortcutTarget(@"C:\Editor\Editor.exe", string.Empty), installed).GetApps();

        Assert.Equal(["Docker Desktop", "Editor", "Visual Studio Code"], result.Apps.Select(app => app.Title).Order());
        Assert.Equal(@"C:\VS Code\Code.exe", result.Apps.Single(app => app.Title == "Visual Studio Code").Path);
    }

    [Fact]
    public void InstalledProgram_AcceptsOnlyAppsWithAWindow()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var app = Path.Combine(windows, "regedit.exe");
        var console = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var uninstaller = Path.Combine(TestFactory.CreateTempDirectory(), "unins000.exe");
        File.Copy(app, uninstaller);
        var cached = Path.Combine(TestFactory.CreateTempDirectory(), "Package Cache", "runtime.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
        File.Copy(app, cached);
        var iconOnly = Path.Combine(TestFactory.CreateTempDirectory(), "Windows", "Installer", "{1}", "ARPPRODUCTICON.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(iconOnly)!);
        File.Copy(app, iconOnly);

        Assert.Equal(app, Create($"\"{app}\",0", windows)?.Path, ignoreCase: true);
        Assert.Equal(app, Create(app, installLocation: null)?.Path, ignoreCase: true);
        Assert.Null(Create(app, TestFactory.CreateTempDirectory()));
        Assert.Null(Create(console, installLocation: null));
        Assert.Null(Create(uninstaller, installLocation: null));
        Assert.Null(Create(cached, installLocation: null));
        Assert.Null(Create(iconOnly, installLocation: null));
        Assert.Null(Create(app + ".missing.exe", installLocation: null));
        Assert.Null(Create(@"C:\App\app.ico", installLocation: null));

        static InstalledProgram? Create(string displayIcon, string? installLocation)
            => RegistryInstalledProgramCatalog.Create("Some App 1.0", displayIcon, installLocation);
    }

    [Fact]
    public void InstalledProgram_WithDamagedText_IsReadOrSkipped()
    {
        var app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe");
        var keyName = @"Software\Winlight.Tests\" + Guid.NewGuid().ToString("N");
        using var uninstall = Registry.CurrentUser.CreateSubKey(keyName);
        try
        {
            Add("Extra terminator", app + "\0", Path.GetDirectoryName(app) + "\0junk");
            Add("Nonsense", "\"<>|?*.exe", "::\\?");
            uninstall.CreateSubKey("Wrong type").SetValue("DisplayName", 5);

            Assert.Equal(app, RegistryInstalledProgramCatalog.TryRead(uninstall, "Extra terminator")?.Path, ignoreCase: true);
            Assert.Null(RegistryInstalledProgramCatalog.TryRead(uninstall, "Nonsense"));
            Assert.Null(RegistryInstalledProgramCatalog.TryRead(uninstall, "Wrong type"));
            Assert.Null(RegistryInstalledProgramCatalog.TryRead(uninstall, "Missing"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyName);
        }

        void Add(string name, string displayIcon, string installLocation)
        {
            using var entry = uninstall.CreateSubKey(name);
            entry.SetValue("DisplayName", name);
            entry.SetValue("DisplayIcon", displayIcon);
            entry.SetValue("InstallLocation", installLocation);
        }
    }

    [Fact]
    public void GetApps_IncludesGameLinksButNotWebsites()
    {
        var folder = TestFactory.CreateTempDirectory();
        File.WriteAllText(Path.Combine(folder, "Dota 2.url"), "[InternetShortcut]\r\nURL=steam://rungameid/570\r\n");
        File.WriteAllText(Path.Combine(folder, "Manual.url"), "[InternetShortcut]\r\nURL=https://example.com/\r\n");
        File.WriteAllText(Path.Combine(folder, "Empty.url"), string.Empty);

        Assert.Equal("Dota 2", Assert.Single(Scan(folder, _ => null).Apps).Title);
    }

    [Fact]
    public void GetApps_SameFolderTwiceAndShortcutsWithArguments_StillFindsTheProgram()
    {
        var folder = CreateShortcuts("My project.lnk");
        var installed = new FakeInstalledProgramCatalog(new InstalledProgram("Visual Studio Code", "Code.exe"));

        var result = new AppIndexer(
            new FakeStoreAppCatalog(), [folder, folder], _ => new ShortcutTarget("Code.exe", @"D:\project"), installed).GetApps();

        Assert.Equal(["My project", "Visual Studio Code"], result.Apps.Select(app => app.Title).Order());
    }

    [Fact]
    public void RegistryInstalledProgramCatalog_ListsPrograms()
        => Assert.NotNull(new RegistryInstalledProgramCatalog().GetPrograms());

    [Fact]
    public void ShellStoreAppCatalog_ListsAppsWithoutWebLinks()
    {
        var apps = new ShellStoreAppCatalog().GetApps();

        Assert.NotNull(apps);
        Assert.DoesNotContain(apps, app => app.AppUserModelId.Contains("://"));
    }

    [Fact]
    public async Task ShellStoreAppCatalog_ReadSeveralTimesAtOnce_AlwaysListsTheApps()
    {
        var reads = Enumerable.Range(0, 4).Select(_ => Task.Run(() => new ShellStoreAppCatalog().GetApps()));

        Assert.DoesNotContain(null, await Task.WhenAll(reads));
    }
}
