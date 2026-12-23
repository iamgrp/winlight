using Xunit;

namespace Winlight.Tests;

public sealed class LauncherLayoutTests
{
    [Theory]
    [InlineData(1366, 728, 1.0, 1.0)]
    [InlineData(1366, 728, 1.25, 1.0)]
    [InlineData(1920, 1040, 1.0, 1.0)]
    [InlineData(1920, 1008, 1.75, 1.0)]
    [InlineData(1920, 1040, 1.0, 2.25)]
    [InlineData(2880, 1704, 2.0, 1.0)]
    [InlineData(3840, 2064, 2.0, 1.5)]
    [InlineData(3840, 2016, 3.0, 1.0)]
    [InlineData(5120, 1392, 1.0, 1.0)]
    [InlineData(1080, 1872, 1.0, 1.0)]
    public void Calculate_AnyDisplay_KeepsEveryStateOnScreen(int width, int height, double dpiScale, double textScale)
    {
        var layout = LauncherLayout.Calculate(width, height, dpiScale, textScale);

        Assert.InRange(layout.Width, 1, width);
        Assert.InRange(layout.Top, 0, height - layout.GetHeight(20));
        Assert.InRange(layout.Top, 0, height - layout.DialogHeight);
    }

    [Fact]
    public void GetHeight_FitsTheResultsUpToALimit()
    {
        var layout = LauncherLayout.Calculate(1920, 1040, 1.0);

        Assert.Equal(60, layout.GetHeight(0));
        Assert.Equal(60 + 17 + 2 * 52, layout.GetHeight(2));
        Assert.Equal(layout.GetHeight(7), layout.GetHeight(20));
    }

    [Fact]
    public void Calculate_SmallLaptop_ShowsSevenFullSizeRows()
    {
        var layout = LauncherLayout.Calculate(1366, 728, 1.0);

        Assert.Equal((680, 52.0, 7), (layout.Width, layout.RowHeight, layout.MaxVisibleRows));
    }
}
