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

    [Fact]
    public void RegisterFirstAvailable_RequestedGestureTaken_FallsBackToDefault()
    {
        var active = HotkeyGesture.RegisterFirstAvailable("Alt+Q", gesture => gesture != "Alt+Q");

        Assert.Equal(HotkeyGesture.DefaultGesture, active);
    }

    [Fact]
    public void RegisterFirstAvailable_EverythingTaken_TriesEachGestureOnceAndReturnsNull()
    {
        var attempts = new List<string>();

        var active = HotkeyGesture.RegisterFirstAvailable("Ctrl+Space", gesture =>
        {
            attempts.Add(gesture);
            return false;
        });

        Assert.Null(active);
        Assert.Equal("Ctrl+Space", attempts[0]);
        Assert.Equal(HotkeyGesture.SupportedOptions.Select(option => option.Gesture).Order(), attempts.Order());
    }
}
