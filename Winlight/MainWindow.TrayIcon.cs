using H.NotifyIcon;
using Serilog;
using System.Drawing;
using Windows.UI.ViewManagement;

namespace Winlight;

public sealed partial class MainWindow
{
    private UISettings? _uiSettings;

    private void ConfigureTrayIcon()
    {
        UpdateTrayIconForTheme();

        _uiSettings = new UISettings();
        _uiSettings.ColorValuesChanged += OnSystemColorValuesChanged;
    }

    private void OnSystemColorValuesChanged(UISettings sender, object args)
        => DispatcherQueue.TryEnqueue(UpdateTrayIconForTheme);

    private void UpdateTrayIconForTheme()
    {
        if (TrayIcon == null)
        {
            return;
        }

        try
        {
            var iconPath = AppAssets.GetTrayIconPath(AppAssets.ShouldUseDarkTrayIcon(), GetTrayIconSize());
            if (!File.Exists(iconPath))
            {
                Log.Warning("Tray icon asset not found at {IconPath}", iconPath);
                return;
            }

            var icoBytes = PngToIcoConverter.ConvertPngToIco(File.ReadAllBytes(iconPath));
            using var stream = new MemoryStream(icoBytes);
            TrayIcon.Icon = new Icon(stream);

            if (!TrayIcon.IsCreated)
            {
                TrayIcon.ForceCreate(false);
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to update tray icon");
        }
    }

    private int GetTrayIconSize()
    {
        var scale = _windowChromeService.GetDpiScale(_hwnd);
        if (scale >= 2.0)
        {
            return 32;
        }

        if (scale >= 1.25)
        {
            return 24;
        }

        return 16;
    }

    private void DisposeTrayIcon()
    {
        if (_uiSettings != null)
        {
            _uiSettings.ColorValuesChanged -= OnSystemColorValuesChanged;
            _uiSettings = null;
        }
    }
}
