using Microsoft.Data.Sqlite;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public interface IIndexingCoordinator : IDisposable
{
    /// <summary>True while the index is being opened or filled, so items may still be missing from results.</summary>
    bool IsBusy { get; }

    /// <summary>Raised on a background thread.</summary>
    event Action? IsBusyChanged;

    void InitializeSchema();

    Task StartAutomaticIndexingAsync();

    void StopAutomaticIndexing();

    Task RebuildIndexAsync(bool isAutomatic = true, CancellationToken cancellationToken = default);
}

public sealed class IndexingCoordinator(IndexManager indexManager, AppIndexer appIndexer, FileIndexer fileIndexer)
    : IIndexingCoordinator
{
    private const int IndexBatchSize = 500;
    private const int HoursBetweenScans = 6;
    private static readonly TimeSpan MinimumReconciliationDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MinimumTimeBetweenReconciliations = TimeSpan.FromMinutes(10);

    private readonly object _stateLock = new();
    private readonly SemaphoreSlim _indexingSemaphore = new(1, 1);
    private readonly CancellationTokenSource _disposal = new();
    private FileWatcherService? _fileWatcher;
    private AppShortcutWatcher? _appWatcher;
    private CancellationTokenSource? _automaticIndexing;
    private DateTime? _lastScanFinished;
    private int _reconciliationPending;
    private int _busyCount;
    private bool _disposed;

    public event Action? IsBusyChanged;

    public bool IsBusy => Volatile.Read(ref _busyCount) > 0;

    public void InitializeSchema()
    {
        using (BeginWork())
        {
            indexManager.Initialize();
        }
    }

    public async Task StartAutomaticIndexingAsync()
    {
        CancellationToken token;
        lock (_stateLock)
        {
            if (_disposed || _automaticIndexing != null)
            {
                return;
            }

            _automaticIndexing = CancellationTokenSource.CreateLinkedTokenSource(_disposal.Token);
            token = _automaticIndexing.Token;
        }

        await RebuildIndexAsync(isAutomatic: true, token).ConfigureAwait(false);
        _ = RunPeriodicIndexingAsync(token);
    }

    public void StopAutomaticIndexing()
    {
        lock (_stateLock)
        {
            if (_automaticIndexing == null)
            {
                return;
            }

            // Not disposed: work that is still winding down may be using the token.
            _automaticIndexing.Cancel();
            _automaticIndexing = null;
            StopWatchers();
        }

        Log.Information("Background indexing stopped");
    }

    /// <summary>
    /// Scans everything and removes what no longer belongs in the index. Scans run one at a time.
    /// </summary>
    public async Task RebuildIndexAsync(bool isAutomatic = true, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource linked;
        lock (_stateLock)
        {
            if (_disposed || (isAutomatic && _automaticIndexing == null))
            {
                return;
            }

            linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                isAutomatic ? _automaticIndexing!.Token : _disposal.Token);
        }

        using (linked)
        {
            await RunExclusiveAsync("Index rebuild", ScanAsync, linked.Token).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        StopAutomaticIndexing();
        lock (_stateLock)
        {
            _disposed = true;
        }

        _disposal.Cancel();
    }

    internal static TimeSpan GetReconciliationDelay(DateTime now, DateTime? lastScanFinished)
    {
        var untilNextAllowed = lastScanFinished + MinimumTimeBetweenReconciliations - now;
        return untilNextAllowed > MinimumReconciliationDelay ? untilNextAllowed.Value : MinimumReconciliationDelay;
    }

    private async Task RunExclusiveAsync(string description, Func<CancellationToken, Task> action, CancellationToken token)
    {
        try
        {
            await _indexingSemaphore.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            // Task.Run keeps file system and database work off the caller's thread, which may be the UI thread.
            await Task.Run(
                async () =>
                {
                    try
                    {
                        indexManager.Initialize();
                        await action(token).ConfigureAwait(false);
                    }
                    catch (SqliteException ex) when (IndexManager.IsCorruption(ex))
                    {
                        Log.Error(ex, "{Operation} found a corrupt index; starting again with a new one", description);
                        indexManager.Initialize();
                        await ScanAsync(token).ConfigureAwait(false);
                    }
                },
                token).ConfigureAwait(false);
            ReleaseUnusedMemory();
        }
        catch (OperationCanceledException)
        {
            Log.Information("{Operation} canceled", description);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "{Operation} failed", description);
        }
        finally
        {
            _indexingSemaphore.Release();
        }
    }

    /// <summary>
    /// Returns what a scan used to Windows. .NET would otherwise keep about 10 MB for as long as Winlight waits in the tray.
    /// </summary>
    private static void ReleaseUnusedMemory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

        // Shell objects free their own memory only once they are finalized.
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private BusyScope BeginWork() => new(this);

    private void ChangeBusyCount(int change)
    {
        var count = Interlocked.Add(ref _busyCount, change);
        if (count == 0 || (count == 1 && change > 0))
        {
            IsBusyChanged?.Invoke();
        }
    }

    private async Task ScanAsync(CancellationToken token)
    {
        using var work = BeginWork();
        var roots = fileIndexer.GetIndexRoots();
        Log.Information("Index scan started for {RootCount} root(s): {Roots}", roots.Count, string.Join(", ", roots));

        // Watch before scanning, so changes made during the scan are not missed.
        RestartWatchers(roots);

        var scan = indexManager.BeginScan();
        var apps = appIndexer.GetApps();
        await indexManager.InsertOrUpdateAsync(apps.Apps, scan).ConfigureAwait(false);

        var policy = new IndexPathPolicy(roots);
        foreach (var root in roots)
        {
            foreach (var batch in fileIndexer.EnumerateDirectory(root, policy, isExplicitRoot: true).Chunk(IndexBatchSize))
            {
                token.ThrowIfCancellationRequested();
                await indexManager.InsertOrUpdateAsync(batch, scan).ConfigureAwait(false);
            }

            Log.Information("Finished scanning {Root}", root);
        }

        var pruned = await indexManager
            .PruneAsync(scan, item => ShouldKeepUnseen(item, policy, apps), cancellationToken: token)
            .ConfigureAwait(false);
        await indexManager.CompactAsync().ConfigureAwait(false);
        _lastScanFinished = DateTime.UtcNow;
        Log.Information("Index scan finished; removed {Pruned} outdated item(s)", pruned);
    }

    private async Task RefreshAppsAsync(CancellationToken token)
    {
        var scan = indexManager.BeginScan();
        var apps = appIndexer.GetApps();
        await indexManager.InsertOrUpdateAsync(apps.Apps, scan).ConfigureAwait(false);
        await indexManager
            .PruneAsync(scan, item => ShouldKeepUnseenApp(item, apps), appsOnly: true, token)
            .ConfigureAwait(false);
    }

    private static bool ShouldKeepUnseen(SearchResult item, IndexPathPolicy policy, AppScanResult apps)
        => item.TypeHint == TypeHints.App
            ? ShouldKeepUnseenApp(item, apps)
            // Items the watcher added during the scan, or in a folder that could not be read, are unseen but still valid.
            : policy.ShouldIndex(item.Path);

    private static bool ShouldKeepUnseenApp(SearchResult item, AppScanResult apps)
        => Path.GetExtension(item.Path).ToLowerInvariant() is ".lnk" or ".url"
            ? !apps.DuplicatePaths.Contains(item.Path) && File.Exists(item.Path)
            : !apps.IsComplete;

    private async Task RunPeriodicIndexingAsync(CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
            for (var hour = 1; await timer.WaitForNextTickAsync(token).ConfigureAwait(false); hour++)
            {
                // Store apps give no signal when installed, so refresh apps hourly. Files are watched and need it less often.
                if (hour % HoursBetweenScans == 0)
                {
                    await RebuildIndexAsync(isAutomatic: true, token).ConfigureAwait(false);
                }
                else
                {
                    await RunExclusiveAsync("App refresh", RefreshAppsAsync, token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Periodic indexing stopped unexpectedly");
        }
    }

    /// <summary>
    /// Schedules one rescan for any number of requests. Without the wait, heavy file activity that overflows the watcher
    /// would trigger one full scan after another.
    /// </summary>
    private void RequestReconciliation(CancellationToken token)
    {
        if (Interlocked.Exchange(ref _reconciliationPending, 1) == 0)
        {
            _ = ReconcileLaterAsync(token);
        }
    }

    private async Task ReconcileLaterAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(GetReconciliationDelay(DateTime.UtcNow, _lastScanFinished), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            Interlocked.Exchange(ref _reconciliationPending, 0);
        }

        await RebuildIndexAsync(isAutomatic: true, token).ConfigureAwait(false);
    }

    private void RestartWatchers(IReadOnlyList<string> roots)
    {
        lock (_stateLock)
        {
            StopWatchers();
            if (_disposed || _automaticIndexing is not { IsCancellationRequested: false } automaticIndexing)
            {
                return;
            }

            // The watchers outlive this scan, so they follow background indexing rather than the scan's own token.
            var watchToken = automaticIndexing.Token;
            _fileWatcher = new FileWatcherService(indexManager, roots, fileIndexer, () => RequestReconciliation(watchToken));
            _appWatcher = new AppShortcutWatcher(
                appIndexer.ShortcutFolders,
                () => _ = RunExclusiveAsync("App refresh", RefreshAppsAsync, watchToken));
        }
    }

    private void StopWatchers()
    {
        _fileWatcher?.Dispose();
        _fileWatcher = null;
        _appWatcher?.Dispose();
        _appWatcher = null;
    }

    private sealed class BusyScope : IDisposable
    {
        private readonly IndexingCoordinator _owner;

        public BusyScope(IndexingCoordinator owner)
        {
            _owner = owner;
            owner.ChangeBusyCount(1);
        }

        public void Dispose() => _owner.ChangeBusyCount(-1);
    }
}
