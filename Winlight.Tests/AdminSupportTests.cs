using Winlight.Models;
using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class AdminSupportTests
{
    [Theory]
    [InlineData("tool.exe", true)]
    [InlineData("TOOL.EXE", true)]
    [InlineData("script.bat", true)]
    [InlineData("script.cmd", true)]
    [InlineData("services.msc", true)]
    [InlineData("setup.msi", false)]
    [InlineData("script.ps1", false)]
    [InlineData("notes.txt", false)]
    [InlineData("game.url", false)]
    [InlineData("LICENSE", false)]
    public void CanRunAsAdmin_File_DependsOnItsType(string fileName, bool expected)
        => Assert.Equal(expected, AdminSupport.CanRunAsAdmin(new SearchResult { Path = @"C:\Test\" + fileName, TypeHint = TypeHints.File }));

    [Fact]
    public void CanRunAsAdmin_FolderNamedLikeAProgram_IsFalse()
        => Assert.False(AdminSupport.CanRunAsAdmin(new SearchResult { Path = @"C:\Test\old.exe", TypeHint = TypeHints.Folder }));

    [Theory]
    [InlineData("cmd.exe", true)]
    [InlineData("license.rtf", false)]
    public void CanRunAsAdmin_Shortcut_DependsOnWhatItOpens(string target, bool expected)
    {
        var path = Path.Combine(TestFactory.CreateTempDirectory(), "test.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.CreateShortcut(path);
        shortcut.TargetPath = Path.Combine(Environment.SystemDirectory, target);
        shortcut.Save();

        Assert.Equal(expected, AdminSupport.CanRunAsAdmin(new SearchResult { Path = path, TypeHint = TypeHints.App }));
        Assert.False(AdminSupport.CanRunAsAdmin(new SearchResult { Path = path + ".missing.lnk", TypeHint = TypeHints.App }));
    }

    [Fact]
    public void CanRunAsAdmin_StoreApps_AsksWindows()
    {
        // Every Windows has Settings, which cannot run as administrator, and some app that can.
        Assert.False(CanRunStoreApp("windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"));
        Assert.False(CanRunStoreApp("Missing.App_123!App"));
        Assert.Contains(new ShellStoreAppCatalog().GetApps()!, app => CanRunStoreApp(app.AppUserModelId));
    }

    private static bool CanRunStoreApp(string id) => AdminSupport.CanRunAsAdmin(IndexedItemFactory.CreateStoreApp("App", id));
}
