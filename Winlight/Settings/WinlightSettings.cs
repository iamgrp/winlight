using Winlight.Services;

namespace Winlight.Settings;

public sealed class WinlightSettings
{
    public bool RunAtStartup { get; set; }

    public bool EnableBackgroundIndexing { get; set; }

    /// <summary>
    /// Indexes every fixed drive instead of only the user's own folders.
    /// </summary>
    public bool IndexAllDrives { get; set; }

    public bool HasCompletedFirstRun { get; set; }

    public bool UseCustomIndexedLocations { get; set; }

    public List<string> IndexedLocations { get; set; } = [];

    public string LauncherHotkey { get; set; } = HotkeyGesture.DefaultGesture;
}
