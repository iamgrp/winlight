using System;
using System.IO;
using System.Text.Json;

namespace Winlight
{
    public class WinlightSettings
    {
        public bool RunAtStartup { get; set; } = true;
        public bool EnableBackgroundIndexing { get; set; } = true;
    }

    public static class SettingsManager
    {
        private static readonly string SettingsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Winlight");
        private static readonly string SettingsFile = Path.Combine(SettingsFolder, "config.json");

        public static WinlightSettings LoadSettings()
        {
            if (!Directory.Exists(SettingsFolder))
            {
                Directory.CreateDirectory(SettingsFolder);
            }

            if (File.Exists(SettingsFile))
            {
                try
                {
                    var json = File.ReadAllText(SettingsFile);
                    var settings = JsonSerializer.Deserialize<WinlightSettings>(json);
                    return settings ?? new WinlightSettings();
                }
                catch
                {
                    // If parsing fails, return default
                    return new WinlightSettings();
                }
            }

            return new WinlightSettings();
        }

        public static void SaveSettings(WinlightSettings settings)
        {
            if (!Directory.Exists(SettingsFolder))
            {
                Directory.CreateDirectory(SettingsFolder);
            }

            try
            {
                var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsFile, json);
            }
            catch
            {
                // Ignore save errors
            }
        }
    }
}
