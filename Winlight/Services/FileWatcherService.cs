using System.Collections.Concurrent;
using Serilog;

namespace Winlight.Services;

public sealed class FileWatcherService : IDisposable
{
    private const int BatchSize = 200;
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(300);

    private readonly IndexManager _indexManager;
    private readonly FileIndexer _fileIndexer;
    private readonly Action? _requestReconciliation;
    private readonly List<FileSystemWatcher> _watchers = [];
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

    public FileWatcherService(
        IndexManager indexManager,
        IEnumerable<string> directoriesToWatch,
        FileIndexer fileIndexer,
        Action? requestReconciliation = null)
    {
        _indexManager = indexManager;
        _fileIndexer = fileIndexer;
        _requestReconciliation = requestReconciliation;
        _debounceTimer = new Timer(_ => _ = ProcessPendingChangesAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        foreach (var dir in DiscoveryRoots.NormalizeAndDeduplicate(directoriesToWatch))
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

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

    private void OnCreatedOrChanged(object sender, FileSystemEventArgs e)
        => QueueChange(new FileChange(e.FullPath, FileChangeKind.Upsert));

    private void OnDeleted(object sender, FileSystemEventArgs e)
        => QueueChange(new FileChange(e.FullPath, FileChangeKind.Delete));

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
        if (_disposed || !await _processLock.WaitAsync(0).ConfigureAwait(false))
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
                    await _indexManager.DeleteTreeAsync(change.Path).ConfigureAwait(false);
                }
                else
                {
                    await UpsertPathAsync(change.Path).ConfigureAwait(false);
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
            await SearchResultBatchWriter.WriteAsync(
                _fileIndexer.EnumerateDirectory(path, isExplicitRoot: true),
                BatchSize,
                (batch, _) => _indexManager.InsertOrUpdateAsync(batch)).ConfigureAwait(false);
            return;
        }

        var result = IndexedItemFactory.Create(path);
        if (result != null)
        {
            await _indexManager.InsertOrUpdateAsync([result]).ConfigureAwait(false);
        }
        else if (!File.Exists(path))
        {
            await _indexManager.DeleteTreeAsync(path).ConfigureAwait(false);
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
