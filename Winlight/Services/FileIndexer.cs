using Winlight.Models;
using Winlight.Settings;
using Serilog;

namespace Winlight.Services;

public sealed class FileIndexer(ISettingsStore? settingsStore = null)
{
    public IReadOnlyList<string> GetIndexRoots()
    {
        var settings = settingsStore?.Load() ?? new WinlightSettings();
        return DiscoveryRoots.GetConfiguredRoots(settings);
    }

    public IEnumerable<SearchResult> EnumerateFilesAndFolders()
        => EnumerateRoots(GetIndexRoots());

    public IEnumerable<SearchResult> EnumerateRoots(IEnumerable<string> roots)
    {
        foreach (var folder in DiscoveryRoots.OrderRootsForIndexing(DiscoveryRoots.NormalizeAndDeduplicate(roots)))
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var item in EnumerateDirectory(folder, isExplicitRoot: true))
            {
                yield return item;
            }
        }
    }

    public IEnumerable<SearchResult> EnumerateDirectory(string root, bool isExplicitRoot)
        => EnumerateDirectory(root, indexRoot: root, isExplicitRoot: isExplicitRoot);

    private static IEnumerable<SearchResult> EnumerateDirectory(string root, string indexRoot, bool isExplicitRoot)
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
            catch (IOException ex)
            {
                Log.Debug(ex, "Skipped inaccessible directory {Dir}", dir);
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

            foreach (var file in SafeEnumerate(dir, FileSystemEnumeration.EnumerateFiles, "files"))
            {
                var item = IndexedItemFactory.Create(file);
                if (item != null)
                {
                    yield return item;
                }
            }

            foreach (var subDirectory in SafeEnumerate(dir, FileSystemEnumeration.EnumerateDirectories, "subdirectories"))
            {
                if (FileSystemEnumeration.ShouldSkipDescendantDirectory(subDirectory, indexRoot))
                {
                    continue;
                }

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
        catch (UnauthorizedAccessException ex)
        {
            Log.Debug(ex, "Skipped unauthorized {Description} in {Dir}", description, directory);
            return [];
        }
        catch (IOException ex)
        {
            Log.Debug(ex, "Skipped inaccessible {Description} in {Dir}", description, directory);
            return [];
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to enumerate {Description} in {Dir}", description, directory);
            return [];
        }
    }
}
