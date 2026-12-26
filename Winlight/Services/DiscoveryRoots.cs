using Microsoft.Win32;
using Winlight.Settings;

namespace Winlight.Services;

public static class DiscoveryRoots
{
    private const string OneDriveAccountsKey = @"Software\Microsoft\OneDrive\Accounts";

    public static IReadOnlyList<string> GetDefaultRoots()
    {
        var roots = new List<string>();
        AddKnownUserFolders(roots);
        return NormalizeAndDeduplicate(roots);
    }

    public static IReadOnlyList<string> GetConfiguredRoots(WinlightSettings settings)
    {
        var drives = settings.IndexAllDrives ? NormalizeAndDeduplicate(GetFixedDriveRoots()) : [];
        return OrderRootsForIndexing(drives.Count > 0 ? drives : GetDefaultRoots());
    }

    public static IReadOnlyList<string> OrderRootsForIndexing(IEnumerable<string> roots)
        => roots
            .OrderBy(IsSystemDriveRoot)
            .ThenBy(root => root, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// True when a path is the root or below it. Both must already be full paths; the root comes from <see cref="NormalizeRoot"/>.
    /// </summary>
    internal static bool IsUnderNormalizedRoot(string path, string normalizedRoot)
        => path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)
            && (path.Length == normalizedRoot.Length
                || Path.EndsInDirectorySeparator(normalizedRoot)
                || path[normalizedRoot.Length] is '\\' or '/');

    public static IEnumerable<string> GetFixedDriveRoots()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            string? root;
            try
            {
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                {
                    continue;
                }

                root = drive.RootDirectory.FullName;
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(root))
            {
                yield return root;
            }
        }
    }

    public static IReadOnlyList<string> NormalizeAndDeduplicate(IEnumerable<string> roots)
    {
        var normalized = roots
            .Where(root => !string.IsNullOrWhiteSpace(root))
            .Select(NormalizeRoot)
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(root => root.Length)
            .ToList();

        var deduplicated = new List<string>();
        foreach (var root in normalized)
        {
            if (!deduplicated.Any(existing => IsUnderNormalizedRoot(root, existing)))
            {
                deduplicated.Add(root);
            }
        }

        return deduplicated;
    }

    public static string NormalizeRoot(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath) ?? fullPath;

        return string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase)
            ? root
            : fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    internal static bool IsSystemDriveRoot(string root)
    {
        var systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        return string.Equals(NormalizeRoot(root), NormalizeRoot(systemDrive), StringComparison.OrdinalIgnoreCase);
    }

    private static void AddKnownUserFolders(List<string> roots)
    {
        AddKnownFolder(roots, Environment.SpecialFolder.DesktopDirectory);
        AddKnownFolder(roots, Environment.SpecialFolder.MyDocuments);
        AddKnownFolder(roots, Environment.SpecialFolder.MyPictures);
        AddKnownFolder(roots, Environment.SpecialFolder.MyVideos);
        AddKnownFolder(roots, Environment.SpecialFolder.MyMusic);

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        roots.Add(Path.Combine(userProfile, "Downloads"));
        using var accounts = Registry.CurrentUser.OpenSubKey(OneDriveAccountsKey);
        roots.AddRange(GetOneDriveFolders(accounts));

        // Still there after signing out of OneDrive, along with the files that were on this PC.
        roots.Add(Environment.GetEnvironmentVariable("OneDrive") ?? string.Empty);
    }

    /// <summary>
    /// Returns the folder of each OneDrive account. Someone can have a personal one and one for work.
    /// </summary>
    internal static IReadOnlyList<string> GetOneDriveFolders(RegistryKey? accounts)
    {
        var folders = new List<string>();
        foreach (var name in accounts?.GetSubKeyNames() ?? [])
        {
            using var account = accounts!.OpenSubKey(name);
            if (account?.GetValue("UserFolder") is string folder && Path.IsPathFullyQualified(folder))
            {
                folders.Add(folder);
            }
        }

        return folders;
    }

    private static void AddKnownFolder(List<string> roots, Environment.SpecialFolder specialFolder)
    {
        var path = Environment.GetFolderPath(specialFolder);
        if (!string.IsNullOrWhiteSpace(path))
        {
            roots.Add(path);
        }
    }
}
