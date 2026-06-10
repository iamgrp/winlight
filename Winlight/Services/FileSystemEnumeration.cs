namespace Winlight.Services;

internal static class FileSystemEnumeration
{
    private static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    private static readonly HashSet<string> SkippedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules",
        ".git",
        ".svn",
        ".hg",
        "$RECYCLE.BIN",
        "System Volume Information"
    };

    private static readonly HashSet<string> SystemDriveSkippedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows",
        "Program Files",
        "Program Files (x86)",
        "ProgramData",
        "$WinREAgent"
    };

    public static IEnumerable<string> EnumerateFiles(string directory)
        => Directory.EnumerateFiles(directory, "*", Options);

    public static IEnumerable<string> EnumerateDirectories(string directory)
        => Directory.EnumerateDirectories(directory, "*", Options);

    public static bool ShouldSkipDescendantDirectory(string path, string indexRoot)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (SkippedDirectoryNames.Contains(name))
        {
            return true;
        }

        return IsSystemDriveRoot(indexRoot) && SystemDriveSkippedDirectoryNames.Contains(name);
    }

    private static bool IsSystemDriveRoot(string indexRoot)
    {
        var systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        return string.Equals(
            DiscoveryRoots.NormalizeRoot(indexRoot),
            DiscoveryRoots.NormalizeRoot(systemDrive),
            StringComparison.OrdinalIgnoreCase);
    }
}
