using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class HotkeyGestureTests
{
    [Fact]
    public void Normalize_FallsBackToDefaultForUnknownGesture()
    {
        var option = HotkeyGesture.Normalize("Ctrl+Alt+Delete");

        Assert.Equal(HotkeyGesture.DefaultGesture, option.Gesture);
    }
}
