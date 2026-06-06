using Winlight.Services;
using Winlight.Settings;
using Xunit;

namespace Winlight.Tests;

public sealed class FileIndexerTests
{
    [Fact]
    public void GetIndexRoots_CustomSettings_ReturnsConfiguredRoots()
    {
        var root = CreateTempDirectory();
        var nested = Path.Combine(root, "Nested");
        Directory.CreateDirectory(nested);
        var settingsStore = new InMemorySettingsStore(new WinlightSettings
        {
            UseCustomIndexedLocations = true,
            IndexedLocations = [nested, root]
        });
        var indexer = new FileIndexer(settingsStore);

        var roots = indexer.GetIndexRoots();

        var rootPath = Assert.Single(roots);
        Assert.Equal(DiscoveryRoots.NormalizeRoot(root), rootPath, ignoreCase: true);
    }

    [Fact]
    public async Task EnumerateDirectory_HiddenSubdirectory_SkipsSubtree()
    {
        var root = CreateTempDirectory();
        var hidden = Path.Combine(root, "Hidden");
        Directory.CreateDirectory(hidden);
        File.SetAttributes(hidden, File.GetAttributes(hidden) | FileAttributes.Hidden);
        var hiddenFile = Path.Combine(hidden, "secret-alpha.txt");
        await File.WriteAllTextAsync(hiddenFile, "hidden");
        var visibleFile = Path.Combine(root, "visible-alpha.txt");
        await File.WriteAllTextAsync(visibleFile, "visible");
        var indexer = new FileIndexer();

        var results = indexer.EnumerateDirectory(root, isExplicitRoot: true).ToList();

        Assert.Contains(results, result => result.Path == visibleFile);
        Assert.DoesNotContain(results, result => result.Path == hiddenFile);
    }

    [Fact]
    public async Task EnumerateDirectory_ExplicitRoot_IncludesRootFolder()
    {
        var root = CreateTempDirectory();
        var child = Path.Combine(root, "child-alpha.txt");
        await File.WriteAllTextAsync(child, "child");
        var indexer = new FileIndexer();

        var results = indexer.EnumerateDirectory(root, isExplicitRoot: true).ToList();

        Assert.Contains(results, result => result.Path == root && result.TypeHint == "Folder");
        Assert.Contains(results, result => result.Path == child);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}
