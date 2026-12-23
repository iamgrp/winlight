using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Serilog;

namespace Winlight.Services;

public sealed record ShortcutTarget(string Path, string Arguments);

/// <summary>
/// Reads which program a .lnk file opens.
/// </summary>
internal static class ShortcutTargetReader
{
    private const int MaxLength = 1024;

    /// <summary>Returns null when the shortcut has no file target or cannot be read.</summary>
    public static ShortcutTarget? Read(string shortcutPath)
    {
        object? link = null;
        try
        {
            link = new ShellLink();
            ((IPersistFile)link).Load(shortcutPath, 0);
            var path = new StringBuilder(MaxLength);
            var arguments = new StringBuilder(MaxLength);
            ((IShellLinkW)link).GetPath(path, path.Capacity, IntPtr.Zero, 0);
            ((IShellLinkW)link).GetArguments(arguments, arguments.Capacity);
            return path.Length == 0 ? null : new ShortcutTarget(path.ToString(), arguments.ToString().Trim());
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read shortcut {Path}", shortcutPath);
            return null;
        }
        finally
        {
            if (link != null)
            {
                Marshal.FinalReleaseComObject(link);
            }
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    // The methods have to stay in this order. Only GetPath and GetArguments are used, and the ones after them are left out.
    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maxPath, IntPtr findData, uint flags);

        void GetIDList(out IntPtr idList);

        void SetIDList(IntPtr idList);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int maxLength);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int maxLength);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int maxLength);
    }
}
