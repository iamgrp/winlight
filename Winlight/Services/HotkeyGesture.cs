using System;
using System.Collections.Generic;
using System.Linq;

namespace Winlight.Services;

public sealed record HotkeyOption(string Gesture, string DisplayName, uint Modifiers, uint VirtualKey)
{
    public override string ToString() => DisplayName;
}

public static class HotkeyGesture
{
    public const string DefaultGesture = "Alt+Space";

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint VkSpace = 0x20;
    private const uint VkK = 0x4B;
    private const uint VkQ = 0x51;

    public static IReadOnlyList<HotkeyOption> SupportedOptions { get; } = new[]
    {
        new HotkeyOption(DefaultGesture, "Alt + Space", ModAlt, VkSpace),
        new HotkeyOption("Ctrl+Space", "Ctrl + Space", ModControl, VkSpace),
        new HotkeyOption("Ctrl+Alt+Space", "Ctrl + Alt + Space", ModControl | ModAlt, VkSpace),
        new HotkeyOption("Ctrl+Shift+Space", "Ctrl + Shift + Space", ModControl | ModShift, VkSpace),
        new HotkeyOption("Ctrl+Alt+K", "Ctrl + Alt + K", ModControl | ModAlt, VkK),
        new HotkeyOption("Alt+Q", "Alt + Q", ModAlt, VkQ)
    };

    public static HotkeyOption Normalize(string? gesture)
    {
        return SupportedOptions.FirstOrDefault(option => string.Equals(option.Gesture, gesture, StringComparison.OrdinalIgnoreCase))
            ?? SupportedOptions[0];
    }

    public static bool IsSupported(string? gesture)
    {
        return SupportedOptions.Any(option => string.Equals(option.Gesture, gesture, StringComparison.OrdinalIgnoreCase));
    }
}
