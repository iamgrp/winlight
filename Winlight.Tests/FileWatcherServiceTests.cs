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
        using var watcher = new FileWatcherService(index, new[] { root });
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
        using var watcher = new FileWatcherService(index, new[] { root });

        File.Delete(path);

        var removed = await TestFactory.WaitForSearchAsync(index, "watcher-deleted-alpha", result => result.Path == path, expected: false);
        Assert.True(removed);
    }
}
