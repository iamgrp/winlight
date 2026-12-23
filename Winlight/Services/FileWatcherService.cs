using System.Collections.Concurrent;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

/// <summary>
/// Keeps the index in step with file changes between scans.
/// </summary>
public sealed class FileWatcherService : IDisposable
{
    private const int BatchSize = 500;
    private const int MaxPendingChanges = 50_000;
    private static readonly TimeSpan BatchDelay = TimeSpan.FromMilliseconds(500);

    private readonly IndexManager _indexManager;
    private readonly FileIndexer _fileIndexer;
    private readonly IndexPathPolicy _policy;
    private readonly Action? _requestReconciliation;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly ConcurrentQueue<FileChange> _pendingChanges = new();
    private readonly SemaphoreSlim _processLock = new(1, 1);
    private readonly Timer _batchTimer;
    private int _batchScheduled;
    private volatile bool _disposed;

    public FileWatcherService(
        IndexManager indexManager,
        IEnumerable<string> directoriesToWatch,
        FileIndexer fileIndexer,
        Action? requestReconciliation = null)
    {
        _indexManager = indexManager;
        _fileIndexer = fileIndexer;
        _requestReconciliation = requestReconciliation;
        _batchTimer = new Timer(_ => _ = ProcessPendingChangesAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        var roots = DiscoveryRoots.NormalizeAndDeduplicate(directoriesToWatch);
        _policy = new IndexPathPolicy(roots);
        foreach (var root in roots)
        {
            TryWatch(root);
        }
    }

    /// <summary>Counts batches written to the index, so tests can tell when the watcher is idle.</summary>
    internal int ProcessedBatchCount { get; private set; }

    public void Dispose()
    {
        _disposed = true;
        _batchTimer.Dispose();
        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }
    }

    private void TryWatch(string root)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
            };
            watcher.Created += (_, e) => Queue(e.FullPath, ChangeKind.Added);
            watcher.Changed += (_, e) => Queue(e.FullPath, ChangeKind.Modified);
            watcher.Deleted += (_, e) => Queue(e.FullPath, ChangeKind.Removed);
            watcher.Renamed += (_, e) =>
            {
                Queue(e.OldFullPath, ChangeKind.Removed);
                Queue(e.FullPath, ChangeKind.Added);
            };
            watcher.Error += (_, e) =>
            {
                Log.Warning(e.GetException(), "File watcher missed changes under {Root}; requesting a rescan", root);
                _requestReconciliation?.Invoke();
            };
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            watcher?.Dispose();
            Log.Warning(ex, "Failed to watch {Root}; only periodic scans will pick up its changes", root);
        }
    }

    private void Queue(string path, ChangeKind kind)
    {
        if (_disposed || _indexManager.OwnsFile(path) || _policy.IsExcludedByName(path))
        {
            return;
        }

        if (_pendingChanges.Count >= MaxPendingChanges)
        {
            Log.Warning("Too many file changes are waiting; requesting a rescan instead");
            _pendingChanges.Clear();
            _requestReconciliation?.Invoke();
            return;
        }

        _pendingChanges.Enqueue(new FileChange(path, kind));
        ScheduleBatch();
    }

    private void ScheduleBatch()
    {
        // Only the first change starts the timer. Restarting it for each one would let steady activity postpone work forever.
        if (Interlocked.Exchange(ref _batchScheduled, 1) != 0)
        {
            return;
        }

        try
        {
            _batchTimer.Change(BatchDelay, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task ProcessPendingChangesAsync()
    {
        await _processLock.WaitAsync().ConfigureAwait(false);
        try
        {
            // Cleared before draining: anything queued from here on schedules the next batch.
            Interlocked.Exchange(ref _batchScheduled, 0);
            if (_disposed)
            {
                return;
            }

            await ApplyAsync(DrainPendingChanges()).ConfigureAwait(false);
            ProcessedBatchCount++;
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                Log.Error(ex, "Failed to process file changes");
                _requestReconciliation?.Invoke();
            }
        }
        finally
        {
            _processLock.Release();
        }
    }

    private Dictionary<string, PathState> DrainPendingChanges()
    {
        // Case-sensitive, because renaming "Notes" to "notes" has to remove the old entry and add the new one.
        var states = new Dictionary<string, PathState>(StringComparer.Ordinal);
        while (_pendingChanges.TryDequeue(out var change))
        {
            states.TryGetValue(change.Path, out var state);
            states[change.Path] = change.Kind switch
            {
                ChangeKind.Removed => new PathState(WasRemoved: true, WasAdded: false),
                ChangeKind.Added => state with { WasAdded = true },
                _ => state
            };
        }

        return states;
    }

    private async Task ApplyAsync(Dictionary<string, PathState> states)
    {
        var skippedFolders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var removed = new List<string>();
        var changedFiles = new List<SearchResult>();
        var addedDirectories = new List<string>();

        foreach (var (path, state) in states)
        {
            var isGone = state.WasRemoved && !state.WasAdded;
            if (isGone || !_policy.ShouldIndex(path, skippedFolders))
            {
                removed.Add(path);
            }
            else if (Directory.Exists(path))
            {
                // A modified folder only means that something inside it changed, and that change has its own event.
                if (state.WasAdded)
                {
                    addedDirectories.Add(path);
                }

                if (state.WasRemoved)
                {
                    removed.Add(path);
                }
            }
            else if (IndexedItemFactory.Create(path) is { } item)
            {
                // Editors often save by replacing the file. Updating the row keeps its usage history.
                changedFiles.Add(item);
            }
            else if (!File.Exists(path))
            {
                removed.Add(path);
            }
        }

        await _indexManager.DeleteTreesAsync(removed).ConfigureAwait(false);
        foreach (var batch in changedFiles.Chunk(BatchSize))
        {
            await _indexManager.InsertOrUpdateAsync(batch).ConfigureAwait(false);
        }

        foreach (var directory in addedDirectories)
        {
            foreach (var batch in _fileIndexer.EnumerateDirectory(directory, _policy).Chunk(BatchSize))
            {
                if (_disposed)
                {
                    return;
                }

                await _indexManager.InsertOrUpdateAsync(batch).ConfigureAwait(false);
            }
        }
    }

    private readonly record struct FileChange(string Path, ChangeKind Kind);

    private readonly record struct PathState(bool WasRemoved, bool WasAdded);

    private enum ChangeKind
    {
        Added,
        Modified,
        Removed
    }
}
