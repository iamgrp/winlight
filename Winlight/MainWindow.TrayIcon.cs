using H.NotifyIcon;
using Serilog;
using System.Drawing;
using System.Runtime.InteropServices;
using WinUIEx.Messaging;

namespace Winlight;

public sealed partial class MainWindow
{
    private const uint WmSettingChange = 0x001A;

    private WindowMessageMonitor? _settingChangeMonitor;

    private void ConfigureTrayIcon()
    {
        UpdateTrayIconForTheme();

        _settingChangeMonitor = new WindowMessageMonitor(_hwnd);
        _settingChangeMonitor.WindowMessageReceived += OnWindowMessageReceived;
    }

    private void OnWindowMessageReceived(object? sender, WindowMessageEventArgs args)
    {
        // Windows sends this for every light/dark change, including one that only affects the taskbar.
        if (args.Message.MessageId == WmSettingChange
            && Marshal.PtrToStringUni(args.Message.LParam) == "ImmersiveColorSet")
        {
            DispatcherQueue.TryEnqueue(UpdateTrayIconForTheme);
        }
    }

    private void UpdateTrayIconForTheme()
    {
        if (TrayIcon == null)
        {
            return;
        }

        try
        {
            var iconPath = AppAssets.GetTrayIconPath(
                AppAssets.ShouldUseDarkTrayIcon(),
                AppAssets.GetTrayIconSize(_windowChromeService.GetDpiScale(_hwnd)));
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

    private void DisposeTrayIcon()
    {
        _settingChangeMonitor?.Dispose();
        _settingChangeMonitor = null;
    }
}
