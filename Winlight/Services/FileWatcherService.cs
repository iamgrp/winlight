using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public class FileWatcherService : IDisposable
{
    private const int BatchSize = 200;
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(300);

    private readonly IndexManager _indexManager;
    private readonly FileIndexer _fileIndexer = new();
    private readonly Action? _requestReconciliation;
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly ConcurrentQueue<FileChange> _pendingChanges = new();
    private readonly SemaphoreSlim _processLock = new(1, 1);
    private readonly Timer _debounceTimer;
    private bool _disposed;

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

    public FileWatcherService(IndexManager indexManager, IEnumerable<string> directoriesToWatch, Action? requestReconciliation = null)
    {
        _indexManager = indexManager;
        _requestReconciliation = requestReconciliation;
        _debounceTimer = new Timer(_ => _ = ProcessPendingChangesAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        foreach (var dir in DiscoveryRoots.NormalizeAndDeduplicate(directoriesToWatch))
        {
            if (Directory.Exists(dir))
            {
                var watcher = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = true,
                    InternalBufferSize = 64 * 1024,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
                };

                watcher.Created += OnCreatedOrChanged;
                watcher.Changed += OnCreatedOrChanged;
                watcher.Deleted += OnDeleted;
                watcher.Renamed += OnRenamed;
                watcher.Error += OnError;

                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
        }
    }

    private void OnCreatedOrChanged(object sender, FileSystemEventArgs e)
    {
        QueueChange(new FileChange(e.FullPath, FileChangeKind.Upsert));
    }

    private void OnDeleted(object sender, FileSystemEventArgs e)
    {
        QueueChange(new FileChange(e.FullPath, FileChangeKind.Delete));
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        QueueChange(new FileChange(e.OldFullPath, FileChangeKind.Delete));
        QueueChange(new FileChange(e.FullPath, FileChangeKind.Upsert));
    }

    private void OnError(object sender, ErrorEventArgs e)
    {
        Log.Warning(e.GetException(), "File watcher reported an error; requesting index reconciliation");
        _requestReconciliation?.Invoke();
    }

    private void QueueChange(FileChange change)
    {
        if (_disposed)
        {
            return;
        }

        _pendingChanges.Enqueue(change);
        _debounceTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
    }

    private async Task ProcessPendingChangesAsync()
    {
        if (_disposed || !await _processLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            var latestChanges = new Dictionary<string, FileChange>(StringComparer.OrdinalIgnoreCase);
            while (_pendingChanges.TryDequeue(out var change))
            {
                latestChanges[change.Path] = change;
            }

            foreach (var change in latestChanges.Values)
            {
                if (change.Kind == FileChangeKind.Delete)
                {
                    await _indexManager.DeleteTreeAsync(change.Path);
                }
                else
                {
                    await UpsertPathAsync(change.Path);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to process file watcher changes");
            _requestReconciliation?.Invoke();
        }
        finally
        {
            _processLock.Release();
        }
    }

    private async Task UpsertPathAsync(string path)
    {
        if (Directory.Exists(path))
        {
            var batch = new List<SearchResult>(BatchSize);
            foreach (var item in _fileIndexer.EnumerateDirectory(path, isExplicitRoot: true))
            {
                batch.Add(item);
                if (batch.Count >= BatchSize)
                {
                    await _indexManager.InsertOrUpdateAsync(batch);
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                await _indexManager.InsertOrUpdateAsync(batch);
            }

            return;
        }

        var result = IndexedItemFactory.Create(path);
        if (result != null)
        {
            await _indexManager.InsertOrUpdateAsync(new[] { result });
        }
        else if (!File.Exists(path))
        {
            await _indexManager.DeleteTreeAsync(path);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _debounceTimer.Dispose();
        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }
    }

    private sealed record FileChange(string Path, FileChangeKind Kind);

    private enum FileChangeKind
    {
        Upsert,
        Delete
    }
}
