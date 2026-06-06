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
}
