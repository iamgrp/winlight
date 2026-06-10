using Winlight.Services;
using Winlight.Settings;
using Xunit;

namespace Winlight.Tests;

public sealed class FileIndexerTests
{
    [Fact]
    public void GetIndexRoots_OrdersNonSystemDrivesBeforeSystemDrive()
    {
        var settingsStore = new InMemorySettingsStore(new WinlightSettings());
        var indexer = new FileIndexer(settingsStore);
        var systemDrive = DiscoveryRoots.NormalizeRoot(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\");
        var roots = indexer.GetIndexRoots().Where(root => root.EndsWith(@":\", StringComparison.OrdinalIgnoreCase)).ToList();

        if (roots.Count < 2)
        {
            return;
        }

        Assert.Equal(systemDrive, roots[^1], ignoreCase: true);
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
    public async Task EnumerateDirectory_SkipsNodeModulesSubtree_IndexesSiblingFolder()
    {
        var root = CreateTempDirectory();
        var nodeModules = Path.Combine(root, "node_modules");
        var package = Path.Combine(nodeModules, "react");
        Directory.CreateDirectory(package);
        await File.WriteAllTextAsync(Path.Combine(package, "index.js"), "package");
        var docs = Path.Combine(root, "docs");
        Directory.CreateDirectory(docs);
        var docFile = Path.Combine(docs, "readme-alpha.txt");
        await File.WriteAllTextAsync(docFile, "readme");
        var indexer = new FileIndexer();

        var results = indexer.EnumerateDirectory(root, isExplicitRoot: true).ToList();

        Assert.Contains(results, result => result.Path == docFile);
        Assert.DoesNotContain(results, result => result.Path.Contains("node_modules", StringComparison.OrdinalIgnoreCase));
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
