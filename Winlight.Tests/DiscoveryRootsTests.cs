using Winlight.Services;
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
}
