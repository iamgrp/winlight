using System.Text.Json;
using Serilog;
using Winlight.Services;

namespace Winlight.Settings;

public sealed class JsonSettingsStore(string? settingsFile = null) : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
    private static readonly string DefaultSettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Winlight",
        "config.json");

    private readonly string _settingsFile = settingsFile ?? DefaultSettingsFile;

    public WinlightSettings Load()
    {
        EnsureSettingsFolder();

        if (!File.Exists(_settingsFile))
        {
            return new WinlightSettings();
        }

        try
        {
            var json = File.ReadAllText(_settingsFile);
            var settings = JsonSerializer.Deserialize<WinlightSettings>(json);
            return settings ?? new WinlightSettings();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to load settings from {SettingsFile}; using defaults", _settingsFile);
            return new WinlightSettings();
        }
    }

    public void Save(WinlightSettings settings)
    {
        EnsureSettingsFolder();

        try
        {
            var json = JsonSerializer.Serialize(settings, SerializerOptions);
            File.WriteAllText(_settingsFile, json);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to save settings to {SettingsFile}", _settingsFile);
        }
    }

    private void EnsureSettingsFolder()
    {
        var folder = Path.GetDirectoryName(_settingsFile);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
        }
    }
}
