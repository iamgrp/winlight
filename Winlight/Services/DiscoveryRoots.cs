namespace Winlight.Services;

public static class DiscoveryRoots
{
    public static IReadOnlyList<string> GetDefaultRoots()
    {
        var roots = new List<string>();

        AddKnownFolder(roots, Environment.SpecialFolder.DesktopDirectory);
        AddKnownFolder(roots, Environment.SpecialFolder.MyDocuments);
        AddKnownFolder(roots, Environment.SpecialFolder.MyPictures);
        AddKnownFolder(roots, Environment.SpecialFolder.MyVideos);
        AddKnownFolder(roots, Environment.SpecialFolder.MyMusic);

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        roots.Add(Path.Combine(userProfile, "Downloads"));

        return NormalizeAndDeduplicate(roots);
    }

    public static IReadOnlyList<string> GetAggressiveRoots() => GetDefaultRoots();

    public static IReadOnlyList<string> GetConfiguredRoots(WinlightSettings settings)
        => settings.UseCustomIndexedLocations
            ? NormalizeAndDeduplicate(settings.IndexedLocations)
            : GetDefaultRoots();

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

    private static void AddKnownFolder(List<string> roots, Environment.SpecialFolder specialFolder)
    {
        var path = Environment.GetFolderPath(specialFolder);
        if (!string.IsNullOrWhiteSpace(path))
        {
            roots.Add(path);
        }
    }
}
