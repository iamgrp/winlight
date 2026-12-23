using Winlight.Services;
using Winlight.Settings;
using Xunit;

namespace Winlight.Tests;

public sealed class JsonSettingsStoreTests
{
    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var store = new JsonSettingsStore(CreateSettingsFilePath());

        var settings = store.Load();

        Assert.False(settings.RunAtStartup);
        Assert.False(settings.EnableBackgroundIndexing);
        Assert.Equal(HotkeyGesture.DefaultGesture, settings.LauncherHotkey);
    }

    [Fact]
    public void SaveThenLoad_Settings_RoundTripsAllFields()
    {
        var store = new JsonSettingsStore(CreateSettingsFilePath());
        var saved = new WinlightSettings
        {
            RunAtStartup = true,
            EnableBackgroundIndexing = true,
            IndexAllDrives = true,
            HasCompletedFirstRun = true,
            UseCustomIndexedLocations = true,
            IndexedLocations = [Path.GetTempPath()],
            LauncherHotkey = "Ctrl+Space"
        };

        store.Save(saved);
        var loaded = store.Load();

        Assert.True(loaded.RunAtStartup);
        Assert.True(loaded.EnableBackgroundIndexing);
        Assert.True(loaded.IndexAllDrives);
        Assert.True(loaded.HasCompletedFirstRun);
        Assert.False(loaded.UseCustomIndexedLocations);
        Assert.Empty(loaded.IndexedLocations);
        Assert.Equal("Ctrl+Space", loaded.LauncherHotkey);
    }

    [Fact]
    public async Task Load_CorruptJson_ReturnsDefaults()
    {
        var path = CreateSettingsFilePath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "{ not valid json");
        var store = new JsonSettingsStore(path);

        var settings = store.Load();

        Assert.False(settings.RunAtStartup);
        Assert.Equal(HotkeyGesture.DefaultGesture, settings.LauncherHotkey);
    }

    [Fact]
    public void Save_ExistingFile_ReplacesItAndLeavesNoTemporaryFile()
    {
        var path = CreateSettingsFilePath();
        var store = new JsonSettingsStore(path);
        store.Save(new WinlightSettings { LauncherHotkey = "Alt+Q" });

        store.Save(new WinlightSettings { LauncherHotkey = "Ctrl+Space" });

        Assert.Equal("Ctrl+Space", store.Load().LauncherHotkey);
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    private static string CreateSettingsFilePath()
    {
        return Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"), "config.json");
    }
}
