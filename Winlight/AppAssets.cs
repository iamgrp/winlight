using Windows.UI.ViewManagement;

namespace Winlight;

internal static class AppAssets
{
    private static readonly string AssetsRoot = Path.Combine(AppContext.BaseDirectory, "Assets");

    public static string ApplicationIconPath =>
        Path.Combine(AssetsRoot, "App Icons", "Winlight.ico");

    public static string GetTrayIconPath(bool darkTaskbar, int size = 16)
    {
        var folder = darkTaskbar ? "System Tray Dark" : "System Tray";
        var prefix = darkTaskbar ? "Winlight_tray_mono" : "Winlight_tray";
        return Path.Combine(AssetsRoot, folder, $"{prefix}_{size}.png");
    }

    public static bool ShouldUseDarkTrayIcon()
    {
        var background = new UISettings().GetColorValue(UIColorType.Background);
        var luminance = (0.299 * background.R + 0.587 * background.G + 0.114 * background.B) / 255;
        return luminance < 0.5;
    }
}
