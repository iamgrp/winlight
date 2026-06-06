using System;
using System.IO;
using System.Collections.Generic;
using Winlight.Models;
using Serilog;

namespace Winlight.Services;

public class FileIndexer
{
    private readonly ISettingsStore? _settingsStore;

    public FileIndexer(ISettingsStore? settingsStore = null)
    {
        _settingsStore = settingsStore;
    }

    public IReadOnlyList<string> GetIndexRoots()
    {
        return _settingsStore == null
            ? DiscoveryRoots.GetDefaultRoots()
            : DiscoveryRoots.GetConfiguredRoots(_settingsStore.Load());
    }

    public IEnumerable<SearchResult> GetFilesAndFolders()
    {
        return EnumerateFilesAndFolders();
    }

    public IEnumerable<SearchResult> EnumerateFilesAndFolders()
    {
        foreach (var folder in GetIndexRoots())
        {
            if (Directory.Exists(folder))
            {
                foreach (var item in EnumerateDirectory(folder, true))
                {
                    yield return item;
                }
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
                files = Array.Empty<string>();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to enumerate files in {Dir}", dir);
                files = Array.Empty<string>();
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
                subDirectories = Array.Empty<string>();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to enumerate subdirectories in {Dir}", dir);
                subDirectories = Array.Empty<string>();
            }

            foreach (var subDirectory in subDirectories)
            {
                pending.Push((subDirectory, false));
            }
        }
    }

}
