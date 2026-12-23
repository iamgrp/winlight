using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class FileWatcherServiceTests
{
    [Fact]
    public async Task CreatedFile_AddsFileToIndex()
    {
        var index = TestFactory.CreateIndex();
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        using var watcher = new FileWatcherService(index, new[] { root }, new FileIndexer());
        var path = Path.Combine(root, "watcher-created-alpha.txt");

        await File.WriteAllTextAsync(path, "created");

        var indexed = await TestFactory.WaitForSearchAsync(index, "watcher-created-alpha", result => result.Path == path);
        Assert.True(indexed);
    }

    [Fact]
    public async Task DeletedFile_RemovesFileFromIndex()
    {
        var index = TestFactory.CreateIndex();
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "watcher-deleted-alpha.txt");
        await File.WriteAllTextAsync(path, "deleted");
        var item = IndexedItemFactory.Create(path);
        Assert.NotNull(item);
        await index.InsertOrUpdateAsync(new[] { item });
        Assert.Contains(await index.SearchAsync("watcher-deleted-alpha", "All"), result => result.Path == path);
        using var watcher = new FileWatcherService(index, new[] { root }, new FileIndexer());

        File.Delete(path);

        var removed = await TestFactory.WaitForSearchAsync(index, "watcher-deleted-alpha", result => result.Path == path, expected: false);
        Assert.True(removed);
    }

    [Fact]
    public async Task RenamedFile_ReplacesOldPathInIndex()
    {
        var index = TestFactory.CreateIndex();
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var oldPath = Path.Combine(root, "watcher-old-alpha.txt");
        var newPath = Path.Combine(root, "watcher-new-alpha.txt");
        await File.WriteAllTextAsync(oldPath, "renamed");
        var item = IndexedItemFactory.Create(oldPath);
        Assert.NotNull(item);
        await index.InsertOrUpdateAsync([item]);
        using var watcher = new FileWatcherService(index, [root], new FileIndexer());

        File.Move(oldPath, newPath);

        var removed = await TestFactory.WaitForSearchAsync(index, "watcher-old-alpha", result => result.Path == oldPath, expected: false);
        var added = await TestFactory.WaitForSearchAsync(index, "watcher-new-alpha", result => result.Path == newPath);
        Assert.True(removed);
        Assert.True(added);
    }

    [Fact]
    public async Task DeletedDirectory_RemovesIndexedSubtree()
    {
        var index = TestFactory.CreateIndex();
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        var directory = Path.Combine(root, "watcher-folder-alpha");
        Directory.CreateDirectory(directory);
        var child = Path.Combine(directory, "watcher-child-alpha.txt");
        await File.WriteAllTextAsync(child, "child");
        var directoryItem = IndexedItemFactory.Create(directory);
        var childItem = IndexedItemFactory.Create(child);
        Assert.NotNull(directoryItem);
        Assert.NotNull(childItem);
        await index.InsertOrUpdateAsync([directoryItem, childItem]);
        using var watcher = new FileWatcherService(index, [root], new FileIndexer());

        Directory.Delete(directory, recursive: true);

        var removed = await TestFactory.WaitForSearchAsync(index, "watcher-child-alpha", result => result.Path == child, expected: false);
        Assert.True(removed);
    }

    [Fact]
    public async Task DatabaseInsideWatchedFolder_DoesNotTriggerItself()
    {
        var root = TestFactory.CreateTempDirectory();
        using var index = new IndexManager(Path.Combine(root, "index.db"));
        index.Initialize();
        using var watcher = new FileWatcherService(index, [root], new FileIndexer());
        await File.WriteAllTextAsync(Path.Combine(root, "trigger-alpha.txt"), "a");
        Assert.True(await TestFactory.WaitForSearchAsync(index, "trigger-alpha", _ => true));
        await Task.Delay(1_500);
        var settled = watcher.ProcessedBatchCount;

        await Task.Delay(3_000);

        Assert.Equal(settled, watcher.ProcessedBatchCount);
        Assert.Empty(await index.SearchAsync("index db"));
    }

    [Fact]
    public async Task RenamedFile_DoesNotReindexItsFolder()
    {
        var index = TestFactory.CreateIndex();
        var folder = Path.Combine(TestFactory.CreateTempDirectory(), "folder");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < 20; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(folder, $"neighbor{i}.txt"), string.Empty);
        }

        var path = Path.Combine(folder, "before-alpha.txt");
        await File.WriteAllTextAsync(path, string.Empty);
        await Task.Delay(500);
        using var watcher = new FileWatcherService(index, [Path.GetDirectoryName(folder)!], new FileIndexer());

        File.Move(path, Path.Combine(folder, "after-alpha.txt"));

        Assert.True(await TestFactory.WaitForSearchAsync(index, "after-alpha", _ => true));
        await Task.Delay(1_500);
        Assert.Empty(await index.SearchAsync("neighbor"));
    }

    [Fact]
    public async Task ExcludedFolders_AreIgnored()
    {
        var index = TestFactory.CreateIndex();
        var root = TestFactory.CreateTempDirectory();
        var modules = Directory.CreateDirectory(Path.Combine(root, "node_modules", "package")).FullName;
        var hidden = Directory.CreateDirectory(Path.Combine(root, "hidden"));
        hidden.Attributes |= FileAttributes.Hidden;
        using var watcher = new FileWatcherService(index, [root], new FileIndexer());

        await File.WriteAllTextAsync(Path.Combine(modules, "excluded-one.js"), string.Empty);
        await File.WriteAllTextAsync(Path.Combine(hidden.FullName, "excluded-two.txt"), string.Empty);
        await File.WriteAllTextAsync(Path.Combine(root, "included.txt"), string.Empty);

        Assert.True(await TestFactory.WaitForSearchAsync(index, "included", _ => true));
        await Task.Delay(1_500);
        Assert.Empty(await index.SearchAsync("excluded"));
    }

    [Fact]
    public async Task FolderMovedIntoRoot_IndexesItsContents()
    {
        var index = TestFactory.CreateIndex();
        var root = TestFactory.CreateTempDirectory();
        var source = Path.Combine(TestFactory.CreateTempDirectory(), "moved");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "inside-alpha.txt"), string.Empty);
        using var watcher = new FileWatcherService(index, [root], new FileIndexer());

        Directory.Move(source, Path.Combine(root, "moved"));

        Assert.True(await TestFactory.WaitForSearchAsync(index, "inside-alpha", _ => true));
    }

    [Fact]
    public async Task FileReplacedBySaving_KeepsUsageHistory()
    {
        var index = TestFactory.CreateIndex();
        var root = TestFactory.CreateTempDirectory();
        var path = Path.Combine(root, "document-alpha.txt");
        await File.WriteAllTextAsync(path, "one");
        await index.InsertOrUpdateAsync([IndexedItemFactory.Create(path)!]);
        await index.IncrementUsageCountAsync(path);
        using var watcher = new FileWatcherService(index, [root], new FileIndexer());

        File.Delete(path);
        await File.WriteAllTextAsync(path, "two");

        Assert.True(await TestFactory.WaitUntilAsync(() => watcher.ProcessedBatchCount > 0));
        Assert.Equal(1, Assert.Single(await index.SearchAsync("document-alpha")).UsageCount);
    }
}
