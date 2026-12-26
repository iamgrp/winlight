using Microsoft.Win32;
using Winlight.Services;
using Winlight.Settings;
using Xunit;

namespace Winlight.Tests;

public sealed class DiscoveryRootsTests
{
    [Fact]
    public void NormalizeAndDeduplicate_RemovesNestedAndDuplicateRoots()
    {
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        var child = Path.Combine(root, "Child");
        Directory.CreateDirectory(child);

        var roots = DiscoveryRoots.NormalizeAndDeduplicate(new[] { child, root, root + Path.DirectorySeparatorChar });

        Assert.Single(roots);
        Assert.Equal(DiscoveryRoots.NormalizeRoot(root), roots[0], ignoreCase: true);
    }

    [Fact]
    public void DefaultRoots_AvoidAppDataAndDriveRoots()
    {
        var roots = DiscoveryRoots.GetDefaultRoots();

        Assert.DoesNotContain(roots, root => root.Contains($"{Path.DirectorySeparatorChar}AppData{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(roots, root => string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ConfiguredRoots_ByDefault_AreOnlyTheUserFoldersPromisedAtFirstRun()
    {
        var roots = DiscoveryRoots.GetConfiguredRoots(new WinlightSettings());

        Assert.Equal(DiscoveryRoots.GetDefaultRoots().Order(), roots.Order());
    }

    [Fact]
    public void OneDriveFolders_AreReadForEveryAccount()
    {
        var keyName = @"Software\Winlight.Tests\" + Guid.NewGuid().ToString("N");
        using var accounts = Registry.CurrentUser.CreateSubKey(keyName);
        try
        {
            SetFolder("Personal", @"C:\Users\Alex\OneDrive");
            SetFolder("Business1", @"D:\OneDrive - Contoso");
            SetFolder("NotSignedIn", folder: null);

            Assert.Equal([@"C:\Users\Alex\OneDrive", @"D:\OneDrive - Contoso"], DiscoveryRoots.GetOneDriveFolders(accounts).Order());
            Assert.Empty(DiscoveryRoots.GetOneDriveFolders(accounts: null));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyName);
        }

        void SetFolder(string account, string? folder)
        {
            using var key = accounts.CreateSubKey(account);
            if (folder != null)
            {
                key.SetValue("UserFolder", folder);
            }
        }
    }

    [Fact]
    public void ConfiguredRoots_IndexAllDrives_ReturnsDriveRoots()
    {
        var roots = DiscoveryRoots.GetConfiguredRoots(new WinlightSettings { IndexAllDrives = true });

        Assert.NotEmpty(roots);
        Assert.All(roots, root => Assert.Equal(Path.GetPathRoot(root), root));
    }
}
