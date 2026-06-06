using Winlight.Models;
using Serilog;

namespace Winlight.Services;

public sealed class FileIndexer(ISettingsStore? settingsStore = null)
{
    public IReadOnlyList<string> GetIndexRoots()
    {
        return settingsStore == null
            ? DiscoveryRoots.GetDefaultRoots()
            : DiscoveryRoots.GetConfiguredRoots(settingsStore.Load());
    }

    public IEnumerable<SearchResult> EnumerateFilesAndFolders()
    {
        foreach (var folder in GetIndexRoots())
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var item in EnumerateDirectory(folder, true))
            {
                yield return item;
            }
        }
    }

    public IEnumerable<SearchResult> EnumerateDirectory(string root, bool isExplicitRoot)
    {
        var pending = new Stack<(string Path, bool IsExplicitRoot)>();
        pending.Push((root, isExplicitRoot));

        while (pending.Count > 0)
        {
            var (dir, explicitRoot) = pending.Pop();
            SearchResult? directoryItem;
            try
            {
                var dirInfo = new DirectoryInfo(dir);
                if (!explicitRoot && (dirInfo.Attributes.HasFlag(FileAttributes.Hidden) || dirInfo.Attributes.HasFlag(FileAttributes.System)))
                {
                    continue;
                }

                directoryItem = IndexedItemFactory.Create(dir);
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to read directory info for {Dir}", dir);
                continue;
            }

            if (directoryItem != null)
            {
                yield return directoryItem;
            }

            foreach (var file in SafeEnumerate(dir, Directory.EnumerateFiles, "files"))
            {
                var item = IndexedItemFactory.Create(file);
                if (item != null)
                {
                    yield return item;
                }
            }

            foreach (var subDirectory in SafeEnumerate(dir, Directory.EnumerateDirectories, "subdirectories"))
            {
                pending.Push((subDirectory, false));
            }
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
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to enumerate {Description} in {Dir}", description, directory);
            return [];
        }
    }
}
