using System.Runtime.InteropServices;

namespace Winlight.Services;

/// <summary>
/// Reads the name Windows shows for a file. Shortcuts such as "dfrgui.lnk" have a different, translated name in the Start menu.
/// </summary>
internal static class ShellDisplayName
{
    private const uint DisplayName = 0x200;

    /// <summary>Returns null when Windows has no name for the file.</summary>
    public static string? Read(string path)
    {
        var info = new FileInfoResult();
        return SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<FileInfoResult>(), DisplayName) == IntPtr.Zero
            || string.IsNullOrWhiteSpace(info.Name)
                ? null
                : info.Name;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoResult
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Name;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref FileInfoResult info, uint size, uint flags);
}
