using System.Runtime.InteropServices;

namespace Winlight.Services;

public interface IWindowChromeService
{
    double GetDpiScale(IntPtr hwnd);

    bool IsVisible(IntPtr hwnd);

    void HideFromTaskbar(IntPtr hwnd);

    void ApplyBorderlessChrome(IntPtr hwnd);

    void Hide(IntPtr hwnd);

    void Show(IntPtr hwnd);

    void BringToForeground(IntPtr hwnd);
}

public sealed class WindowChromeService : IWindowChromeService
{
    private const int DwmwaBorderColor = 34;
    private const int DwmwaColorNone = unchecked((int)0xFFFFFFFE);
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpDoNotRound = 1;
    private const int DwmwaVisibleFrameBorderThickness = 37;

    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const int WsBorder = 0x00800000;
    private const int WsDlgFrame = 0x00400000;
    private const int WsThickFrame = 0x00040000;
    private const int WsCaption = WsBorder | WsDlgFrame;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExAppWindow = 0x00040000;
    private const int SwHide = 0;
    private const int SwShow = 5;

    public double GetDpiScale(IntPtr hwnd)
    {
        return GetDpiForWindow(hwnd) / 96.0;
    }

    public bool IsVisible(IntPtr hwnd) => IsWindowVisible(hwnd);

    public void HideFromTaskbar(IntPtr hwnd)
    {
        var style = GetWindowLong(hwnd, GwlExStyle);
        style |= WsExToolWindow;
        style &= ~WsExAppWindow;
        SetWindowLong(hwnd, GwlExStyle, style);
    }

    public void ApplyBorderlessChrome(IntPtr hwnd)
    {
        var style = GetWindowLong(hwnd, GwlStyle);
        style &= ~WsCaption;
        style &= ~WsThickFrame;
        SetWindowLong(hwnd, GwlStyle, style);

        var colorNone = DwmwaColorNone;
        DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref colorNone, sizeof(int));

        var cornerPreference = DwmwcpDoNotRound;
        DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref cornerPreference, sizeof(int));

        var borderThickness = 0;
        DwmSetWindowAttribute(hwnd, DwmwaVisibleFrameBorderThickness, ref borderThickness, sizeof(int));
    }

    public void Hide(IntPtr hwnd) => ShowWindow(hwnd, SwHide);

    public void Show(IntPtr hwnd) => ShowWindow(hwnd, SwShow);

    public void BringToForeground(IntPtr hwnd)
    {
        ShowWindow(hwnd, SwShow);
        BringWindowToTop(hwnd);
        SetForegroundWindow(hwnd);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
