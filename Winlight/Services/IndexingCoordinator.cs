using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

public sealed class IndexingCoordinator : IIndexingCoordinator
{
    private const int IndexBatchSize = 500;

    private readonly IndexManager _indexManager;
    private readonly AppIndexer _appIndexer;
    private readonly FileIndexer _fileIndexer;
    private readonly SemaphoreSlim _indexingSemaphore = new(1, 1);
    private FileWatcherService? _fileWatcher;
    private PeriodicTimer? _reconciliationTimer;
    private CancellationTokenSource? _indexingCancellation;
    private bool _automaticIndexingEnabled;
    private bool _disposed;

    public IndexingCoordinator(IndexManager indexManager, AppIndexer appIndexer, FileIndexer fileIndexer)
    {
        _indexManager = indexManager;
        _appIndexer = appIndexer;
        _fileIndexer = fileIndexer;
    }

    public void InitializeSchema()
    {
        _indexManager.Initialize();
    }

    public async Task StartAutomaticIndexingAsync()
    {
        if (_disposed || _automaticIndexingEnabled)
        {
            return;
        }

        _automaticIndexingEnabled = true;
        await RebuildIndexAsync();
        EnsureFileWatcher();
        StartPeriodicReconciliation();
    }

    public void StopAutomaticIndexing()
    {
        if (_disposed)
        {
            return;
        }

        _automaticIndexingEnabled = false;
        _indexingCancellation?.Cancel();
        _indexingCancellation?.Dispose();
        _indexingCancellation = null;
        _fileWatcher?.Dispose();
        _fileWatcher = null;
        _reconciliationTimer?.Dispose();
        _reconciliationTimer = null;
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

        await _indexingSemaphore.WaitAsync(CancellationToken.None);
        try
        {
            activeCancellationToken.ThrowIfCancellationRequested();
            _indexManager.Initialize();

            var scanId = _indexManager.BeginScan();
            var apps = await Task.Run(() => _appIndexer.GetApps().ToList(), activeCancellationToken);
            await InsertBatchAsync(apps, scanId, activeCancellationToken);

            await Task.Run(
                async () => await InsertStreamingBatchesAsync(_fileIndexer.EnumerateFilesAndFolders(), scanId, activeCancellationToken),
                activeCancellationToken);

            var pruned = await _indexManager.PruneMissingFromScanAsync(scanId);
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

        _automaticIndexingEnabled = false;
        _indexingCancellation?.Cancel();
        _indexingCancellation?.Dispose();
        _indexingCancellation = null;
        _fileWatcher?.Dispose();
        _fileWatcher = null;
        _reconciliationTimer?.Dispose();
        _reconciliationTimer = null;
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
            while (await timer.WaitForNextTickAsync())
            {
                if (!_automaticIndexingEnabled)
                {
                    break;
                }

                await RebuildIndexAsync(isAutomatic: true, CancellationToken.None);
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

    private async Task InsertStreamingBatchesAsync(IEnumerable<SearchResult> results, string scanId, CancellationToken cancellationToken)
    {
        var batch = new List<SearchResult>(IndexBatchSize);
        foreach (var result in results)
        {
            cancellationToken.ThrowIfCancellationRequested();
            batch.Add(result);
            if (batch.Count >= IndexBatchSize)
            {
                await InsertBatchAsync(batch, scanId, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await InsertBatchAsync(batch, scanId, cancellationToken);
        }
    }

    private Task InsertBatchAsync(List<SearchResult> batch, string scanId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _indexManager.InsertOrUpdateAsync(batch, scanId);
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

        _fileWatcher = new FileWatcherService(_indexManager, _fileIndexer.GetIndexRoots(), () => _ = RebuildIndexAsync(isAutomatic: true, CancellationToken.None));
    }
}
