using System;
using System.Collections.Generic;
using System.IO;
using Winlight.Models;

namespace Winlight.Services;

public class FileWatcherService : IDisposable
{
    private readonly IndexManager _indexManager;
    private readonly List<FileSystemWatcher> _watchers = new();

    public bool EnableRaisingEvents
    {
        set
        {
            foreach (var watcher in _watchers)
            {
                watcher.EnableRaisingEvents = value;
            }
        }
    }

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) 
    { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp" };
    
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) 
    { ".mp4", ".mkv", ".avi", ".mov", ".wmv" };

    public FileWatcherService(IndexManager indexManager, IEnumerable<string> directoriesToWatch)
    {
        _indexManager = indexManager;
        foreach (var dir in directoriesToWatch)
        {
            if (Directory.Exists(dir))
            {
                var watcher = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };
                
                watcher.Created += OnCreated;
                watcher.Deleted += OnDeleted;
                watcher.Renamed += OnRenamed;
                
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
        }
    }

    private void OnCreated(object sender, FileSystemEventArgs e)
    {
        var isDir = Directory.Exists(e.FullPath);
        var ext = Path.GetExtension(e.FullPath);
        var typeHint = isDir ? "Folder" : "File";
        
        if (!isDir)
        {
            if (ImageExtensions.Contains(ext)) typeHint = "Image";
            else if (VideoExtensions.Contains(ext)) typeHint = "Video";
        }

        var item = new SearchResult
        {
            Id = e.FullPath,
            Title = Path.GetFileName(e.FullPath),
            Subtitle = Path.GetDirectoryName(e.FullPath) ?? "",
            Path = e.FullPath,
            TypeHint = typeHint
        };
        
        _ = _indexManager.InsertOrUpdateAsync(new[] { item });
    }

    private void OnDeleted(object sender, FileSystemEventArgs e)
    {
        _ = _indexManager.DeleteAsync(e.FullPath);
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        _ = _indexManager.DeleteAsync(e.OldFullPath);
        OnCreated(sender, e);
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }
    }
}
