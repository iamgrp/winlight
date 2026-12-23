using Serilog;
using Winlight.Models;
using Winlight.Settings;

namespace Winlight.Services;

public sealed class FileIndexer(ISettingsStore? settingsStore = null, IReadOnlyList<string>? roots = null)
{
    private static readonly EnumerationOptions EnumerationOptions = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public IReadOnlyList<string> GetIndexRoots()
    {
        if (roots != null)
        {
            return roots;
        }

        var settings = settingsStore?.Load() ?? new WinlightSettings();
        return DiscoveryRoots.GetConfiguredRoots(settings);
    }

    /// <summary>
    /// Returns a root folder and everything indexable below it.
    /// </summary>
    public IEnumerable<SearchResult> EnumerateRoot(string root)
        => EnumerateDirectory(root, new IndexPathPolicy([root]), isExplicitRoot: true);

    /// <summary>
    /// Returns a folder and everything indexable below it.
    /// </summary>
    /// <param name="isExplicitRoot">Set for folders chosen for indexing, which are included even when hidden.</param>
    public IEnumerable<SearchResult> EnumerateDirectory(string directory, IndexPathPolicy policy, bool isExplicitRoot = false)
    {
        var pending = new Stack<(string Path, bool IsExplicitRoot)>();
        pending.Push((directory, isExplicitRoot));

        while (pending.Count > 0)
        {
            var (current, isRoot) = pending.Pop();
            if (!isRoot && IsHiddenOrInaccessible(current))
            {
                continue;
            }

            var directoryItem = IndexedItemFactory.Create(current);
            if (directoryItem != null)
            {
                yield return directoryItem;
            }

            foreach (var file in SafeEnumerate(current, path => Directory.EnumerateFiles(path, "*", EnumerationOptions), "files"))
            {
                var item = IndexedItemFactory.Create(file);
                if (item != null)
                {
                    yield return item;
                }
            }

            foreach (var subdirectory in SafeEnumerate(current, path => Directory.EnumerateDirectories(path, "*", EnumerationOptions), "subdirectories"))
            {
                if (!policy.IsExcludedByName(subdirectory))
                {
                    pending.Push((subdirectory, false));
                }
            }
        }
    }

    private static bool IsHiddenOrInaccessible(string directory)
    {
        try
        {
            return (File.GetAttributes(directory) & (FileAttributes.Hidden | FileAttributes.System)) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug(ex, "Skipped inaccessible directory {Directory}", directory);
            return true;
        }
    }

    private static IReadOnlyList<string> SafeEnumerate(
        string directory,
        Func<string, IEnumerable<string>> enumerate,
        string description)
    {
        try
        {
            return enumerate(directory).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug(ex, "Skipped inaccessible {Description} in {Directory}", description, directory);
            return [];
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to enumerate {Description} in {Directory}", description, directory);
            return [];
        }
    }
}
