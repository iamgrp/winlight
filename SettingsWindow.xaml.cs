using Microsoft.UI.Xaml;
using Microsoft.UI.Windowing;
using WinRT.Interop;
using System;

namespace Winlight;

public sealed partial class SettingsWindow : Window
{
    public event EventHandler? RebuildRequested;

    public SettingsWindow()
    {
        InitializeComponent();
        var hWnd = WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        appWindow.Resize(new Windows.Graphics.SizeInt32(500, 400));
    }

    private void RebuildIndex_Click(object sender, RoutedEventArgs e)
    {
        RebuildRequested?.Invoke(this, EventArgs.Empty);
    }
}
