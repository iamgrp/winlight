using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class IndexedItemFactoryTests
{
    [Theory]
    [InlineData(".jpg", "Image")]
    [InlineData(".heic", "Image")]
    [InlineData(".mp4", "Video")]
    [InlineData(".webm", "Video")]
    [InlineData(".mp3", "Audio")]
    [InlineData(".flac", "Audio")]
    [InlineData(".pdf", "Document")]
    [InlineData(".docx", "Document")]
    [InlineData(".zip", "Archive")]
    [InlineData(".7z", "Archive")]
    [InlineData(".exe", "Executable")]
    [InlineData(".ps1", "Executable")]
    [InlineData(".cs", "Code")]
    [InlineData(".json", "Code")]
    [InlineData(".unknown", "File")]
    public async Task CommonExtensions_ClassifiesType(string extension, string expectedType)
    {
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "sample" + extension);
        await File.WriteAllTextAsync(path, "sample");

        var result = IndexedItemFactory.Create(path);

        Assert.NotNull(result);
        Assert.Equal(expectedType, result.TypeHint);
    }
}
