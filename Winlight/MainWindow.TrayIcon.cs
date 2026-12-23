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

            var icoBytes = File.ReadAllBytes(iconPath).ConvertPngToIco();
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

    private void NotifyFromTray(string title, string message)
    {
        try
        {
            TrayIcon.ShowNotification(title, message);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to show tray notification");
        }
    }

    private int GetTrayIconSize()
    {
        var scale = _windowChromeService.GetDpiScale(_hwnd);
        return scale switch
        {
            >= 2.0 => 32,
            >= 1.25 => 24,
            _ => 16
        };
    }

    private void DisposeTrayIcon()
    {
        if (_uiSettings == null)
        {
            return;
        }

        _uiSettings.ColorValuesChanged -= OnSystemColorValuesChanged;
        _uiSettings = null;
    }
}
