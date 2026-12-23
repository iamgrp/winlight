using Winlight.Services;
using Winlight.Settings;
using Xunit;

namespace Winlight.Tests;

public sealed class WinlightSettingsTests
{
    [Fact]
    public void Defaults_DoNotRunAtStartupOrIndexInBackground()
    {
        var settings = new WinlightSettings();

        Assert.False(settings.RunAtStartup);
        Assert.False(settings.EnableBackgroundIndexing);
        Assert.False(settings.IndexAllDrives);
        Assert.False(settings.HasCompletedFirstRun);
        Assert.False(settings.UseCustomIndexedLocations);
        Assert.Empty(settings.IndexedLocations);
        Assert.Equal(HotkeyGesture.DefaultGesture, settings.LauncherHotkey);
    }
}
