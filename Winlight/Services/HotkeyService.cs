using System;
using System.Runtime.InteropServices;
using Serilog;

namespace Winlight.Services;

public interface IHotkeyService : IDisposable
{
    bool RegisterHotkey(IntPtr hwnd, string gesture, Action callback);
}

public sealed class HotkeyService : IHotkeyService
{
    private const int HotkeyId = 9000;
    private const uint WmHotkey = 0x0312;

    private readonly SubclassProc _subclassDelegate;
    private IntPtr _hwnd;
    private Action? _callback;
    private bool _hotkeyRegistered;
    private bool _subclassInstalled;

    public HotkeyService()
    {
        _subclassDelegate = WindowSubClass;
    }

    public bool RegisterHotkey(IntPtr hwnd, string gesture, Action callback)
    {
        _hwnd = hwnd;
        _callback = callback;

        EnsureSubclassInstalled();
        if (_hotkeyRegistered)
        {
            UnregisterHotKey(_hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }

        var option = HotkeyGesture.Normalize(gesture);
        _hotkeyRegistered = RegisterHotKey(_hwnd, HotkeyId, option.Modifiers, option.VirtualKey);
        if (!_hotkeyRegistered)
        {
            Log.Warning("Failed to register global hotkey {Gesture}. Win32 error: {Error}", option.DisplayName, Marshal.GetLastWin32Error());
        }

        return _hotkeyRegistered;
    }

    private void EnsureSubclassInstalled()
    {
        if (_subclassInstalled)
        {
            return;
        }

        _subclassInstalled = SetWindowSubclass(_hwnd, _subclassDelegate, 1, IntPtr.Zero);
        if (!_subclassInstalled)
        {
            Log.Warning("Failed to subclass main window. Win32 error: {Error}", Marshal.GetLastWin32Error());
        }
    }

    public void Dispose()
    {
        if (_hotkeyRegistered)
        {
            UnregisterHotKey(_hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }

        if (_subclassInstalled)
        {
            RemoveWindowSubclass(_hwnd, _subclassDelegate, 1);
            _subclassInstalled = false;
        }
    }

    private IntPtr WindowSubClass(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, IntPtr dwRefData)
    {
        if (uMsg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            _callback?.Invoke();
        }

        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, IntPtr dwRefData);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);
}
