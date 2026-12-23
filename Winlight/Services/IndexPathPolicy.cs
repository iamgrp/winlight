namespace Winlight.Services;

/// <summary>
/// Decides which paths belong in the index. Scans, the file watcher and pruning all use it, so an item one of them
/// leaves out is never added by another.
/// </summary>
public sealed class IndexPathPolicy
{
    private const FileAttributes SkippedDirectoryAttributes = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;

    private static readonly HashSet<string> SkippedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules",
        ".git",
        ".svn",
        ".hg",
        "$RECYCLE.BIN",
        "System Volume Information"
    };

    private static readonly HashSet<string> SkippedSystemDriveFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows",
        "Program Files",
        "Program Files (x86)",
        "ProgramData",
        "$WinREAgent"
    };

    private readonly IReadOnlyList<string> _roots;
    private readonly IReadOnlyList<string> _excludedTrees;

    public IndexPathPolicy(IEnumerable<string> roots, IEnumerable<string>? excludedTrees = null)
    {
        _roots = roots.Select(DiscoveryRoots.NormalizeRoot).ToList();

        // An excluded tree only applies below a root. A root inside one was chosen deliberately.
        _excludedTrees = (excludedTrees ?? GetDefaultExcludedTrees())
            .Where(tree => !string.IsNullOrWhiteSpace(tree))
            .Select(DiscoveryRoots.NormalizeRoot)
            .Where(tree => _roots.Any(root => DiscoveryRoots.IsUnderNormalizedRoot(tree, root)
                && !string.Equals(tree, root, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>
    /// Judges a path by its text alone. Cheap enough to run for every file system event.
    /// </summary>
    public bool IsExcludedByName(string path)
    {
        var root = FindRoot(path);
        if (root == null || _excludedTrees.Any(tree => DiscoveryRoots.IsUnderNormalizedRoot(path, tree)))
        {
            return true;
        }

        var isTopLevel = true;
        foreach (var segment in GetSegmentsBelow(path, root))
        {
            if (SkippedDirectoryNames.Contains(segment) || (isTopLevel && IsSkippedTopLevelFolder(segment, root)))
            {
                return true;
            }

            isTopLevel = false;
        }

        return false;
    }

    /// <summary>
    /// Also checks the attributes of the item and of each folder between it and its root.
    /// </summary>
    /// <param name="skippedFolders">Remembers folder attributes while a batch of related paths is checked.</param>
    public bool ShouldIndex(string path, Dictionary<string, bool>? skippedFolders = null)
    {
        if (IsExcludedByName(path))
        {
            return false;
        }

        var root = FindRoot(path)!;
        if (IsSamePath(path, root))
        {
            return Directory.Exists(path);
        }

        try
        {
            var attributes = File.GetAttributes(path);
            var skipped = attributes.HasFlag(FileAttributes.Directory) ? SkippedDirectoryAttributes : FileAttributes.ReparsePoint;
            if ((attributes & skipped) != 0)
            {
                return false;
            }

            for (var parent = Path.GetDirectoryName(path); parent != null && !IsSamePath(parent, root); parent = Path.GetDirectoryName(parent))
            {
                if (skippedFolders == null || !skippedFolders.TryGetValue(parent, out var isSkipped))
                {
                    isSkipped = (File.GetAttributes(parent) & SkippedDirectoryAttributes) != 0;
                    skippedFolders?.Add(parent, isSkipped);
                }

                if (isSkipped)
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private string? FindRoot(string path)
        => _roots.FirstOrDefault(root => DiscoveryRoots.IsUnderNormalizedRoot(path, root));

    private static IEnumerable<string> GetSegmentsBelow(string path, string root)
        => path.Length <= root.Length
            ? []
            : path[root.Length..].Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries);

    private static bool IsSkippedTopLevelFolder(string name, string root)
        => SkippedSystemDriveFolders.Contains(name) && DiscoveryRoots.IsSystemDriveRoot(root);

    private static bool IsSamePath(string left, string right)
        => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> GetDefaultExcludedTrees()
    {
        // Windows hides AppData, so scans skip it anyway. Listing it here lets the watcher drop its constant churn early.
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            yield return Path.Combine(userProfile, "AppData");
        }

        yield return AppDataPaths.LocalFolder;
        yield return AppDataPaths.RoamingFolder;
    }
}
