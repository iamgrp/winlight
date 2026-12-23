using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class ShellIconReaderTests
{
    [Fact]
    public void Read_ExistingFile_ReturnsAVisibleIcon()
    {
        var icon = ShellIconReader.Read(Path.Combine(Environment.SystemDirectory, "notepad.exe"), 48);

        Assert.NotNull(icon);
        Assert.Equal((48, 48, 48 * 48 * 4), (icon.Width, icon.Height, icon.Pixels.Length));
        Assert.Contains(icon.Pixels.Where((_, index) => index % 4 == 3), alpha => alpha > 0);
    }

    [Fact]
    public void Read_MissingFile_ReturnsNull()
        => Assert.Null(ShellIconReader.Read(@"C:\missing\nothing.exe", 48));

    [Fact]
    public void GetKey_SharesIconsByTypeExceptForAppsAndFolders()
    {
        static string Key(string title, string typeHint) => ResultIconCache.GetKey(TestFactory.Result(title, title, typeHint));

        Assert.Equal(Key("a.pdf", "Document"), Key("b.pdf", "Document"));
        Assert.NotEqual(Key("a.pdf", "Document"), Key("a.txt", "Document"));
        Assert.NotEqual(Key("One", "App"), Key("Two", "App"));
        Assert.NotEqual(Key("Downloads", "Folder"), Key("Projects", "Folder"));
    }
}
