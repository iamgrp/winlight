using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class IndexPathPolicyTests
{
    private static readonly string SystemDrive = Path.GetPathRoot(Environment.SystemDirectory)!;

    [Theory]
    [InlineData(@"Windows\System32\notepad.exe", true)]
    [InlineData(@"Projects\Windows\readme.txt", false)]
    [InlineData(@"Projects\node_modules\react\index.js", true)]
    [InlineData(@"Projects\.git\config", true)]
    [InlineData(@"Projects\app\main.cs", false)]
    public void IsExcludedByName_SystemDriveRoot_SkipsSystemAndToolFolders(string relativePath, bool isExcluded)
    {
        var policy = new IndexPathPolicy([SystemDrive]);

        Assert.Equal(isExcluded, policy.IsExcludedByName(Path.Combine(SystemDrive, relativePath)));
    }

    [Fact]
    public void IsExcludedByName_AppDataBelowRoot_IsExcluded()
    {
        var policy = new IndexPathPolicy([SystemDrive]);

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        Assert.True(policy.IsExcludedByName(Path.Combine(localAppData, "Winlight", "index.db-wal")));
    }

    [Fact]
    public void IsExcludedByName_OutsideRoots_IsExcluded()
    {
        var policy = new IndexPathPolicy([@"C:\Docs"]);

        Assert.True(policy.IsExcludedByName(@"C:\Docs2\file.txt"));
        Assert.False(policy.IsExcludedByName(@"C:\Docs\file.txt"));
    }

    [Fact]
    public async Task ShouldIndex_HiddenAncestor_ReturnsFalse()
    {
        var root = TestFactory.CreateTempDirectory();
        var hidden = Directory.CreateDirectory(Path.Combine(root, "hidden"));
        hidden.Attributes |= FileAttributes.Hidden;
        var nested = Path.Combine(Directory.CreateDirectory(Path.Combine(hidden.FullName, "nested")).FullName, "file.txt");
        var visible = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(nested, string.Empty);
        await File.WriteAllTextAsync(visible, string.Empty);
        var policy = new IndexPathPolicy([root]);

        Assert.False(policy.ShouldIndex(nested));
        Assert.True(policy.ShouldIndex(visible));
        Assert.False(policy.ShouldIndex(Path.Combine(root, "missing.txt")));
    }
}
