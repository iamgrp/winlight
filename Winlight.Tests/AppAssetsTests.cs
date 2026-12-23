using Xunit;

namespace Winlight.Tests;

public sealed class AppAssetsTests
{
    [Theory]
    [InlineData(1.0, 16)]
    [InlineData(1.25, 20)]
    [InlineData(1.5, 24)]
    [InlineData(1.75, 32)]
    [InlineData(2.0, 32)]
    [InlineData(3.0, 32)]
    public void TrayIconIsNotEnlargedWhenABiggerOneExists(double dpiScale, int expected)
        => Assert.Equal(expected, AppAssets.GetTrayIconSize(dpiScale));
}
