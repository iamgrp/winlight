using Winlight.Settings;

namespace Winlight.Services;

public static class DiscoveryRoots
{
    public static IReadOnlyList<string> GetDefaultRoots()
    {
        var roots = new List<string>();
        AddKnownUserFolders(roots);
        return NormalizeAndDeduplicate(roots);
    }

    public static IReadOnlyList<string> GetConfiguredRoots(WinlightSettings settings)
    {
        var roots = GetFixedDriveRoots().ToList();
        if (roots.Count == 0)
        {
            return OrderRootsForIndexing(GetDefaultRoots());
        }
        return OrderRootsForIndexing(NormalizeAndDeduplicate(roots));
    }

    public static IReadOnlyList<string> OrderRootsForIndexing(IEnumerable<string> roots)
        => roots
            .OrderBy(IsSystemDriveRoot)
            .ThenBy(root => root, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static bool IsUnderRoot(string path, string root)
    {
        var normalizedPath = NormalizeRoot(path);
        var normalizedRoot = NormalizeRoot(root);

        if (string.Equals(normalizedPath, normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var rootWithSeparator = normalizedRoot.EndsWith(Path.DirectorySeparatorChar)
            ? normalizedRoot
            : normalizedRoot + Path.DirectorySeparatorChar;

        return normalizedPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsUnderAnyRoot(string path, IEnumerable<string> roots)
        => roots.Any(root => IsUnderRoot(path, root));

    public static IEnumerable<string> GetFixedDriveRoots()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            string? root = null;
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
            if (!deduplicated.Any(existing => IsSameOrNested(root, existing)))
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

    private static bool IsSystemDriveRoot(string root)
    {
        var systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        return string.Equals(NormalizeRoot(root), NormalizeRoot(systemDrive), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrNested(string path, string possibleParent)
    {
        if (string.Equals(path, possibleParent, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var parentWithSeparator = possibleParent.EndsWith(Path.DirectorySeparatorChar)
            ? possibleParent
            : possibleParent + Path.DirectorySeparatorChar;

        return path.StartsWith(parentWithSeparator, StringComparison.OrdinalIgnoreCase);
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
