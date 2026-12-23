using Microsoft.Win32;
using Windows.UI.ViewManagement;

namespace Winlight;

internal static class AppAssets
{
    private static readonly string AssetsRoot = Path.Combine(AppContext.BaseDirectory, "Assets");

    private const string PersonalizeKey =
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static string ApplicationIconPath =>
        Path.Combine(AssetsRoot, "App Icons", "Winlight.ico");

    public static string GetTrayIconPath(bool darkTaskbar, int size = 16)
    {
        var folder = darkTaskbar ? "System Tray Dark" : "System Tray";
        var prefix = darkTaskbar ? "Winlight_tray_mono" : "Winlight_tray";
        return Path.Combine(AssetsRoot, folder, $"{prefix}_{size}.png");
    }

    /// <summary>Picks the smallest tray icon that Windows does not have to enlarge, up to the largest one there is.</summary>
    public static int GetTrayIconSize(double dpiScale) => dpiScale switch
    {
        <= 1.0 => 16,
        <= 1.25 => 20,
        <= 1.5 => 24,
        _ => 32
    };

    public static bool ShouldUseDarkTrayIcon()
    {
        if (!new AccessibilitySettings().HighContrast)
        {
            // The taskbar has its own light/dark setting, which can differ from the one for apps.
            return Registry.GetValue(PersonalizeKey, "SystemUsesLightTheme", 0) is not 1;
        }

        var background = new UISettings().GetColorValue(UIColorType.Background);
        var luminance = (0.299 * background.R + 0.587 * background.G + 0.114 * background.B) / 255;
        return luminance < 0.5;
    }
}
