using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public interface IIndexingCoordinator : IDisposable
{
    void InitializeSchema();

    Task StartAutomaticIndexingAsync();

    void StopAutomaticIndexing();

    Task RebuildIndexAsync(bool isAutomatic = true, CancellationToken cancellationToken = default);
}

public sealed class IndexingCoordinator(IndexManager indexManager, AppIndexer appIndexer, FileIndexer fileIndexer)
    : IIndexingCoordinator
{
    private const int IndexBatchSize = 500;

    private readonly SemaphoreSlim _indexingSemaphore = new(1, 1);
    private FileWatcherService? _fileWatcher;
    private PeriodicTimer? _reconciliationTimer;
    private CancellationTokenSource? _indexingCancellation;
    private bool _automaticIndexingEnabled;
    private bool _disposed;

    public void InitializeSchema() => indexManager.Initialize();

    public async Task StartAutomaticIndexingAsync()
    {
        if (_disposed || _automaticIndexingEnabled)
        {
            return;
        }

        _automaticIndexingEnabled = true;
        await RebuildIndexAsync().ConfigureAwait(false);
        EnsureFileWatcher();
        StartPeriodicReconciliation();
    }

    public void StopAutomaticIndexing()
    {
        if (_disposed)
        {
            return;
        }

        StopIndexingResources();
        Log.Information("Background indexing stopped");
    }

    public async Task RebuildIndexAsync(bool isAutomatic = true, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        if (isAutomatic && !_automaticIndexingEnabled)
        {
            return;
        }

        var activeCancellationToken = cancellationToken;
        if (isAutomatic)
        {
            _indexingCancellation?.Cancel();
            _indexingCancellation?.Dispose();
            _indexingCancellation = new CancellationTokenSource();
            activeCancellationToken = _indexingCancellation.Token;
        }

        await _indexingSemaphore.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            activeCancellationToken.ThrowIfCancellationRequested();
            indexManager.Initialize();

            var scanId = indexManager.BeginScan();
            var apps = await Task.Run(() => appIndexer.GetApps().ToList(), activeCancellationToken).ConfigureAwait(false);
            await InsertBatchAsync(apps, scanId, activeCancellationToken).ConfigureAwait(false);

            await Task.Run(
                async () => await SearchResultBatchWriter.WriteAsync(
                    fileIndexer.EnumerateFilesAndFolders(),
                    IndexBatchSize,
                    (batch, token) => InsertBatchAsync(batch, scanId, token),
                    activeCancellationToken).ConfigureAwait(false),
                activeCancellationToken).ConfigureAwait(false);

            var pruned = await indexManager.PruneMissingFromScanAsync(scanId).ConfigureAwait(false);
            Log.Information("Index rebuild completed. ScanId={ScanId}; Pruned={Pruned}", scanId, pruned);

            EnsureFileWatcher(recreate: true);
        }
        catch (OperationCanceledException)
        {
            Log.Information("Index rebuild canceled");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to rebuild index");
        }
        finally
        {
            _indexingSemaphore.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        StopIndexingResources();
        _disposed = true;
    }

    private void StartPeriodicReconciliation()
    {
        if (_reconciliationTimer != null || !_automaticIndexingEnabled)
        {
            return;
        }

        var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        _reconciliationTimer = timer;
        _ = RunPeriodicReconciliationAsync(timer);
    }

    private async Task RunPeriodicReconciliationAsync(PeriodicTimer timer)
    {
        try
        {
            while (await timer.WaitForNextTickAsync().ConfigureAwait(false))
            {
                if (!_automaticIndexingEnabled)
                {
                    break;
                }

                await RebuildIndexAsync(isAutomatic: true, CancellationToken.None).ConfigureAwait(false);
                EnsureFileWatcher();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Periodic reconciliation loop failed");
        }
        finally
        {
            if (ReferenceEquals(_reconciliationTimer, timer))
            {
                _reconciliationTimer = null;
            }
        }
    }

    private Task InsertBatchAsync(IReadOnlyList<SearchResult> batch, string scanId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return indexManager.InsertOrUpdateAsync(batch, scanId);
    }

    private void EnsureFileWatcher(bool recreate = false)
    {
        if (_disposed || !_automaticIndexingEnabled)
        {
            return;
        }

        if (recreate && _fileWatcher != null)
        {
            _fileWatcher.Dispose();
            _fileWatcher = null;
        }

        if (_fileWatcher != null)
        {
            _fileWatcher.EnableRaisingEvents = true;
            return;
        }

        _fileWatcher = new FileWatcherService(
            indexManager,
            fileIndexer.GetIndexRoots(),
            fileIndexer,
            () => _ = RebuildIndexAsync(isAutomatic: true, CancellationToken.None));
    }

    private void StopIndexingResources()
    {
        _automaticIndexingEnabled = false;
        _indexingCancellation?.Cancel();
        _indexingCancellation?.Dispose();
        _indexingCancellation = null;
        _fileWatcher?.Dispose();
        _fileWatcher = null;
        _reconciliationTimer?.Dispose();
        _reconciliationTimer = null;
    }
}
