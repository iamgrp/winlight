using System.Text.Json;

using Serilog;

using Winlight.Services;

namespace Winlight.Settings;

public sealed class JsonSettingsStore(string? settingsFile = null) : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
    private static readonly string DefaultSettingsFile = Path.Combine(AppDataPaths.RoamingFolder, "config.json");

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
            var settings = JsonSerializer.Deserialize<WinlightSettings>(json) ?? new WinlightSettings();
            NormalizeLegacySettings(settings);
            return settings;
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

            // Write a complete file first, then swap it in, so an interrupted save cannot leave half a file behind.
            var temporaryFile = _settingsFile + ".tmp";
            using (var stream = new FileStream(temporaryFile, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(json);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryFile, _settingsFile, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to save settings to {SettingsFile}", _settingsFile);
        }
    }

    private static void NormalizeLegacySettings(WinlightSettings settings)
    {
        // The indexed-folders UI was removed, so ignore folder lists saved by older versions.
        settings.UseCustomIndexedLocations = false;
        settings.IndexedLocations.Clear();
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
