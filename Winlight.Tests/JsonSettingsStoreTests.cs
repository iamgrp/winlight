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
            HasCompletedFirstRun = true,
            UseCustomIndexedLocations = true,
            IndexedLocations = [Path.GetTempPath()],
            LauncherHotkey = "Ctrl+Space"
        };

        store.Save(saved);
        var loaded = store.Load();

        Assert.True(loaded.RunAtStartup);
        Assert.True(loaded.EnableBackgroundIndexing);
        Assert.True(loaded.HasCompletedFirstRun);
        Assert.True(loaded.UseCustomIndexedLocations);
        Assert.Equal(saved.IndexedLocations, loaded.IndexedLocations);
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

    private static string CreateSettingsFilePath()
    {
        return Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"), "config.json");
    }
}
