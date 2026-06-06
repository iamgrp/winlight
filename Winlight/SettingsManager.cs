using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Serilog;
using Winlight.Services;

namespace Winlight;

public sealed class WinlightSettings
{
    public bool RunAtStartup { get; set; }

    public bool EnableBackgroundIndexing { get; set; }

    public bool HasCompletedFirstRun { get; set; }

    public bool UseCustomIndexedLocations { get; set; }

    public List<string> IndexedLocations { get; set; } = new();

    public string LauncherHotkey { get; set; } = HotkeyGesture.DefaultGesture;
}

public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
    private static readonly string SettingsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Winlight");
    private static readonly string SettingsFile = Path.Combine(SettingsFolder, "config.json");

    public WinlightSettings Load()
    {
        Directory.CreateDirectory(SettingsFolder);

        if (!File.Exists(SettingsFile))
        {
            return new WinlightSettings();
        }

        try
        {
            var json = File.ReadAllText(SettingsFile);
            var settings = JsonSerializer.Deserialize<WinlightSettings>(json);
            return settings ?? new WinlightSettings();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to load settings from {SettingsFile}; using defaults", SettingsFile);
            return new WinlightSettings();
        }
    }

    public void Save(WinlightSettings settings)
    {
        Directory.CreateDirectory(SettingsFolder);

        try
        {
            var json = JsonSerializer.Serialize(settings, SerializerOptions);
            File.WriteAllText(SettingsFile, json);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to save settings to {SettingsFile}", SettingsFile);
        }
    }
}

public static class SettingsManager
{
    private static readonly JsonSettingsStore Store = new();

    public static WinlightSettings LoadSettings()
    {
        return Store.Load();
    }

    public static void SaveSettings(WinlightSettings settings)
    {
        Store.Save(settings);
    }
}
