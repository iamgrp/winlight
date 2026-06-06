using Winlight.Models;
using Serilog;

namespace Winlight.Services;

public class FileIndexer(ISettingsStore? settingsStore = null)
{
    public IReadOnlyList<string> GetIndexRoots()
    {
        return settingsStore == null
            ? DiscoveryRoots.GetDefaultRoots()
            : DiscoveryRoots.GetConfiguredRoots(settingsStore.Load());
    }

    public IEnumerable<SearchResult> GetFilesAndFolders() => EnumerateFilesAndFolders();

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

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(dir);
            }
            catch (UnauthorizedAccessException)
            {
                files = [];
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to enumerate files in {Dir}", dir);
                files = [];
            }

            foreach (var file in files)
            {
                var item = IndexedItemFactory.Create(file);
                if (item != null)
                {
                    yield return item;
                }
            }

            IEnumerable<string> subDirectories;
            try
            {
                subDirectories = Directory.EnumerateDirectories(dir);
            }
            catch (UnauthorizedAccessException)
            {
                subDirectories = [];
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to enumerate subdirectories in {Dir}", dir);
                subDirectories = [];
            }

            foreach (var subDirectory in subDirectories)
            {
                pending.Push((subDirectory, false));
            }
        }
    }

}
