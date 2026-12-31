using System.Runtime.InteropServices;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

/// <summary>
/// Tells whether Windows can run something as administrator.
/// </summary>
internal static class AdminSupport
{
    /// <summary>The name Windows gives the command.</summary>
    public const string Verb = "runas";

    // Asking Windows about every file would be simpler, but takes up to a second for a shortcut.
    private static readonly HashSet<string> ProgramExtensions = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".bat", ".cmd", ".msc" };

    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(3);

    public static bool CanRunAsAdmin(SearchResult result)
    {
        if (result.TypeHint == TypeHints.Folder)
        {
            return false;
        }

        if (result.Path.StartsWith(IndexedItemFactory.StoreAppPathPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AskWindows(result.Path);
        }

        var extension = Path.GetExtension(result.Path);
        if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            extension = Path.GetExtension(ShortcutTargetReader.Read(result.Path)?.Path);
        }

        return extension != null && ProgramExtensions.Contains(extension);
    }

    /// <summary>
    /// Looks for the command in the menu that Windows shows for an app. Many Store apps do not have it.
    /// </summary>
    private static bool AskWindows(string path)
    {
        var isOffered = false;
        var thread = new Thread(() =>
        {
            try
            {
                isOffered = HasMenuCommand(path);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to read the commands of {Path}", path);
            }
        })
        {
            IsBackground = true,
            Name = "Winlight app commands"
        };

        // Shell objects require a single-threaded apartment.
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (thread.Join(LongestWait))
        {
            return isOffered;
        }

        Log.Warning("Windows took too long to list the commands of {Path}", path);
        return false;
    }

    private static bool HasMenuCommand(string path)
    {
        const uint firstId = 1;
        const uint lastId = 0x7FFF;
        const uint verbName = 4;

        // Leaves out commands such as "Pin to Start", which are slow to prepare and keep waiting while the PC is locked.
        const uint mainCommandsOnly = 1;
        const int maxLength = 256;

        var itemId = typeof(IShellItem).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemId, out var item) < 0 || item == null)
        {
            return false;
        }

        object? handler = null;
        var menu = CreatePopupMenu();
        var name = Marshal.AllocCoTaskMem(maxLength * sizeof(char));
        try
        {
            var menuHandler = new Guid("3981e225-f559-11d3-8e3a-00c04f6837d5");
            var contextMenuId = typeof(IContextMenu).GUID;
            if (item.BindToHandler(IntPtr.Zero, ref menuHandler, ref contextMenuId, out handler) < 0
                || handler is not IContextMenu commands
                || commands.QueryContextMenu(menu, 0, firstId, lastId, mainCommandsOnly) < 0)
            {
                return false;
            }

            for (var position = 0; position < GetMenuItemCount(menu); position++)
            {
                // Separators and submenus have no id in this range.
                var id = GetMenuItemID(menu, position);
                if (id is >= firstId and <= lastId
                    && commands.GetCommandString(id - firstId, verbName, IntPtr.Zero, name, maxLength) == 0
                    && string.Equals(Marshal.PtrToStringUni(name), Verb, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            DestroyMenu(menu);
            Marshal.FreeCoTaskMem(name);
            if (handler != null)
            {
                Marshal.FinalReleaseComObject(handler);
            }

            Marshal.FinalReleaseComObject(item);
        }
    }

    // Only the first method is used, and the ones after it are left out.
    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object? handler);
    }

    // The methods have to stay in this order.
    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    private interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr menu, uint position, uint firstId, uint lastId, uint flags);

        [PreserveSig]
        int InvokeCommand(IntPtr command);

        [PreserveSig]
        int GetCommandString(nuint command, uint kind, IntPtr reserved, IntPtr name, uint maxLength);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem? item);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern int GetMenuItemCount(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern uint GetMenuItemID(IntPtr menu, int position);
}
