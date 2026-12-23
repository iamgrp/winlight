using Xunit;

namespace Winlight.Tests;

public sealed class LauncherLayoutTests
{
    [Theory]
    [InlineData(1366, 728, 1.0)]
    [InlineData(1920, 1040, 1.0)]
    [InlineData(1920, 1008, 1.75)]
    [InlineData(2560, 1504, 2.0)]
    [InlineData(2880, 1704, 2.0)]
    [InlineData(3840, 2064, 2.0)]
    [InlineData(3840, 2280, 2.5)]
    [InlineData(3840, 2016, 3.0)]
    [InlineData(5120, 1392, 1.0)]
    [InlineData(1080, 1872, 1.0)]
    public void Calculate_AnyDisplay_KeepsExpandedWindowOnScreen(int width, int height, double dpiScale)
    {
        var layout = LauncherLayout.Calculate(width, height, dpiScale);

        Assert.InRange(layout.Width, 1, width);
        Assert.InRange(layout.Top, 0, height - layout.ExpandedHeight);
    }

    [Fact]
    public void Calculate_StandardDisplay_KeepsOriginalSize()
    {
        var layout = LauncherLayout.Calculate(1920, 1040, 1.0);

        Assert.Equal((768, 84, 450), (layout.Width, layout.CollapsedHeight, layout.ExpandedHeight));
    }
}
