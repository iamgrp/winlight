using Microsoft.Data.Sqlite;
using Dapper;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public sealed class IndexManager : ISearchIndex, IDisposable
{
    private const int CandidateLimit = 500;
    private const int BusyRetryCount = 8;
    private const string SearchResultColumns = """
                                                       i.Id,
                                                       i.Title,
                                                       COALESCE(i.Subtitle, '') AS Subtitle,
                                                       i.Path,
                                                       i.TypeHint,
                                                       COALESCE(i.Extension, '') AS Extension,
                                                       COALESCE(i.ParentPath, '') AS ParentPath,
                                                       COALESCE(i.NormalizedTitle, '') AS NormalizedTitle,
                                                       COALESCE(i.NormalizedPath, '') AS NormalizedPath,
                                                       COALESCE(i.Acronym, '') AS Acronym,
                                                       COALESCE(i.LastModified, 0) AS LastModified,
                                                       COALESCE(i.LastLaunched, 0) AS LastLaunched,
                                                       COALESCE(i.UsageCount, 0) AS UsageCount
                                               """;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly SemaphoreSlim _readLock = new(1, 1);
    private SqliteConnection? _readConnection;

    internal int ReadConnectionOpenCount { get; private set; }

    public IndexManager(string? dbPath = null)
    {
        string databasePath;
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appFolder = Path.Combine(appData, "Winlight");
            Directory.CreateDirectory(appFolder);
            databasePath = Path.Combine(appFolder, "index.db");
        }
        else
        {
            var folder = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                Directory.CreateDirectory(folder);
            }

            databasePath = dbPath;
        }

        _connectionString = CreateConnectionString(databasePath).ConnectionString;
    }

    public void Dispose()
    {
        _writeLock.Dispose();
        _readLock.Dispose();
        _readConnection?.Dispose();
    }

    public void Initialize()
    {
        _writeLock.Wait();
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            IndexSchema.Initialize(connection);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public string BeginScan() => Guid.NewGuid().ToString("N");

    public Task InsertOrUpdateAsync(IEnumerable<SearchResult> results)
    {
        return InsertOrUpdateAsync(results, scanId: null);
    }

    public Task InsertOrUpdateAsync(IEnumerable<SearchResult> results, string? scanId)
        => ExecuteWriteAsync(() => InsertOrUpdateCoreAsync(results, scanId));

    private async Task InsertOrUpdateCoreAsync(IEnumerable<SearchResult> results, string? scanId)
    {
        var items = results.Select(result => IndexItemStorageMapper.PrepareForStorage(result, scanId)).ToList();
        if (items.Count == 0)
        {
            return;
        }

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync().ConfigureAwait(false);

        const string sql = """
                                       INSERT INTO Items (
                                           Id,
                                           Title,
                                           Subtitle,
                                           Path,
                                           TypeHint,
                                           Extension,
                                           ParentPath,
                                           NormalizedTitle,
                                           NormalizedPath,
                                           Acronym,
                                           LastModified,
                                           LastSeenScanId
                                       )
                                       VALUES (
                                           @Id,
                                           @Title,
                                           @Subtitle,
                                           @Path,
                                           @TypeHint,
                                           @Extension,
                                           @ParentPath,
                                           @NormalizedTitle,
                                           @NormalizedPath,
                                           @Acronym,
                                           @LastModified,
                                           @LastSeenScanId
                                       )
                                       ON CONFLICT(Id) DO UPDATE SET
                                           Title=excluded.Title,
                                           Subtitle=excluded.Subtitle,
                                           Path=excluded.Path,
                                           TypeHint=excluded.TypeHint,
                                           Extension=excluded.Extension,
                                           ParentPath=excluded.ParentPath,
                                           NormalizedTitle=excluded.NormalizedTitle,
                                           NormalizedPath=excluded.NormalizedPath,
                                           Acronym=excluded.Acronym,
                                           LastModified=excluded.LastModified,
                                           LastSeenScanId=COALESCE(excluded.LastSeenScanId, Items.LastSeenScanId);
                           """;

        await connection.ExecuteAsync(sql, items, transaction).ConfigureAwait(false);
        await transaction.CommitAsync().ConfigureAwait(false);
    }

    public Task<int> PruneMissingFromScanAsync(string scanId, IReadOnlyList<string>? scannedRoots = null, int batchSize = 1000)
        => ExecuteWriteAsync(() => PruneMissingFromScanCoreAsync(scanId, scannedRoots, batchSize));

    private async Task<int> PruneMissingFromScanCoreAsync(string scanId, IReadOnlyList<string>? scannedRoots, int batchSize)
    {
        var removed = 0;

        while (true)
        {
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync().ConfigureAwait(false);
            var candidates = (await connection.QueryAsync<SearchResult>("""
                                                                                        SELECT Id, Path
                                                                                        FROM Items
                                                                                        WHERE LastSeenScanId IS NULL OR LastSeenScanId <> @ScanId
                                                                                        LIMIT @BatchSize;
                                                                        """, new { ScanId = scanId, BatchSize = batchSize }).ConfigureAwait(false)).ToList();

            if (candidates.Count == 0)
            {
                return removed;
            }

            var missingIds = new List<string>();
            var existingIds = new List<string>();
            var skippedIds = new List<string>();
            foreach (var candidate in candidates)
            {
                if (scannedRoots is { Count: > 0 } && !DiscoveryRoots.IsUnderAnyRoot(candidate.Path, scannedRoots))
                {
                    skippedIds.Add(candidate.Id);
                    continue;
                }

                if (PathStillExists(candidate.Path))
                {
                    existingIds.Add(candidate.Id);
                }
                else
                {
                    missingIds.Add(candidate.Id);
                }
            }

            await using var transaction = await connection.BeginTransactionAsync().ConfigureAwait(false);
            if (missingIds.Count > 0)
            {
                removed += await connection.ExecuteAsync("DELETE FROM Items WHERE Id IN @Ids;", new { Ids = missingIds }, transaction).ConfigureAwait(false);
            }

            var idsToUpdate = existingIds.Concat(skippedIds).ToList();
            if (idsToUpdate.Count > 0)
            {
                await connection.ExecuteAsync("UPDATE Items SET LastSeenScanId = @ScanId WHERE Id IN @Ids;", new { ScanId = scanId, Ids = idsToUpdate }, transaction).ConfigureAwait(false);
            }

            await transaction.CommitAsync().ConfigureAwait(false);
        }
    }

    public Task<List<SearchResult>> SearchAsync(string query, string filter = "All", CancellationToken cancellationToken = default)
        => Task.Run(() => SearchCoreAsync(query, filter, cancellationToken), cancellationToken);

    private async Task<List<SearchResult>> SearchCoreAsync(string query, string filter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        try
        {
            var normalizedQuery = SearchText.Normalize(query);
            var queryTokens = SearchText.Tokenize(normalizedQuery);
            var ftsQuery = SearchText.BuildFtsPrefixQuery(normalizedQuery);

            if (SearchText.IsSimpleFtsQuery(normalizedQuery) && !string.IsNullOrWhiteSpace(ftsQuery))
            {
                var ftsCandidates = await QueryFtsCandidatesAsync(ftsQuery, filter, cancellationToken).ConfigureAwait(false);
                var ftsResults = RankCandidates(ftsCandidates, query, normalizedQuery, queryTokens, cancellationToken);
                if (ftsResults.Count > 0)
                {
                    return ftsResults;
                }
            }

            var candidates = await QueryCandidatesAsync(query, filter, cancellationToken).ConfigureAwait(false);
            return RankCandidates(candidates, query, normalizedQuery, queryTokens, cancellationToken);
        }
        catch (SqliteException ex)
        {
            Log.Warning(ex, "Search failed for query {Query}", query);
            return new List<SearchResult>();
        }
    }

    private static List<SearchResult> RankCandidates(
        IReadOnlyList<SearchResult> candidates,
        string query,
        string normalizedQuery,
        string[] queryTokens,
        CancellationToken cancellationToken)
    {
        var matches = new List<SearchResult>(Math.Min(candidates.Count, 20));
        foreach (var result in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Score = SearchRanker.Score(result, query, normalizedQuery, queryTokens);
            if (result.Score > 0)
            {
                matches.Add(result);
            }
        }

        return matches
            .OrderByDescending(result => result.Score)
            .ThenBy(result => result.Title, StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();
    }

    public Task IncrementUsageCountAsync(string id)
        => ExecuteWriteAsync(() => IncrementUsageCountCoreAsync(id));

    private async Task IncrementUsageCountCoreAsync(string id)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);

        const string sql = """
                                       UPDATE Items
                                       SET UsageCount = COALESCE(UsageCount, 0) + 1,
                                           LastLaunched = @Now
                                       WHERE Id = @Id;
                           """;

        await connection.ExecuteAsync(sql, new { Id = id, Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() }).ConfigureAwait(false);
    }

    public Task DeleteTreeAsync(string path)
        => ExecuteWriteAsync(() => DeleteTreeCoreAsync(path));

    private async Task DeleteTreeCoreAsync(string path)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);

        var prefix = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        await connection.ExecuteAsync("""
                                                  DELETE FROM Items
                                                  WHERE Id = @Path
                                                     OR Path = @Path
                                                     OR Path LIKE @Prefix ESCAPE '\';
                                      """, new
        {
            Path = path,
            Prefix = SearchText.EscapeLike(prefix) + "%"
        }).ConfigureAwait(false);
    }

    private async Task<List<SearchResult>> QueryCandidatesAsync(string query, string filter, CancellationToken cancellationToken)
    {
        await _readLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var connection = await GetReadConnectionAsync().ConfigureAwait(false);
            var candidateQuery = IndexCandidateQuery.Create(query, CandidateLimit);
            var filterClause = GetFilterClause(filter);
            var sql = $"""
                                   SELECT
                                       {SearchResultColumns}
                                   FROM Items i
                                   WHERE ({candidateQuery.WhereClause})
                                     {filterClause}
                                   ORDER BY
                                       CASE
                                           WHEN i.NormalizedTitle = @NormalizedQuery THEN 1
                                           WHEN i.NormalizedTitle LIKE @PrefixQuery ESCAPE '\' THEN 2
                                           WHEN i.Acronym LIKE @PrefixQuery ESCAPE '\' THEN 2
                                           WHEN i.NormalizedTitle LIKE @ContainsQuery ESCAPE '\' THEN 3
                                           WHEN i.NormalizedPath LIKE @ContainsQuery ESCAPE '\' THEN 4
                                           ELSE 5
                                       END
                                   LIMIT @CandidateLimit;
                       """;

            var command = new CommandDefinition(sql, candidateQuery, cancellationToken: cancellationToken);
            var results = await connection.QueryAsync<SearchResult>(command).ConfigureAwait(false);
            return results.ToList();
        }
        finally
        {
            _readLock.Release();
        }
    }

    private async Task<List<SearchResult>> QueryFtsCandidatesAsync(string ftsQuery, string filter, CancellationToken cancellationToken)
    {
        await _readLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var connection = await GetReadConnectionAsync().ConfigureAwait(false);
            var filterClause = GetFilterClause(filter);
            var sql = $"""
                                   SELECT
                                       {SearchResultColumns}
                                   FROM Items i
                                   WHERE i.rowid IN (
                                       SELECT rowid
                                       FROM ItemsSearch
                                       WHERE ItemsSearch MATCH @FtsQuery
                                   )
                                     {filterClause}
                                   LIMIT @CandidateLimit;
                       """;

            var command = new CommandDefinition(sql, new { FtsQuery = ftsQuery, CandidateLimit }, cancellationToken: cancellationToken);
            var results = await connection.QueryAsync<SearchResult>(command).ConfigureAwait(false);
            return results.ToList();
        }
        finally
        {
            _readLock.Release();
        }
    }

    private async Task<SqliteConnection> GetReadConnectionAsync()
    {
        if (_readConnection is { State: System.Data.ConnectionState.Open })
        {
            return _readConnection;
        }

        _readConnection?.Dispose();
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await ApplyReadPerformancePragmasAsync(connection).ConfigureAwait(false);
        _readConnection = connection;
        ReadConnectionOpenCount++;
        return connection;
    }

    private static async Task ApplyReadPerformancePragmasAsync(SqliteConnection connection)
    {
        await connection.ExecuteAsync("PRAGMA temp_store = MEMORY;").ConfigureAwait(false);
        await connection.ExecuteAsync("PRAGMA cache_size = -16384;").ConfigureAwait(false);
        await connection.ExecuteAsync("PRAGMA mmap_size = 268435456;").ConfigureAwait(false);
    }

    private static bool PathStillExists(string path)
    {
        return File.Exists(path) || Directory.Exists(path);
    }

    private static string GetFilterClause(string filter)
    {
        return filter switch
        {
            "Apps" or "App" => "AND i.TypeHint = 'App'",
            "FilesAndFolders" => "AND i.TypeHint <> 'App'",
            "Image" => "AND i.TypeHint = 'Image'",
            "Video" => "AND i.TypeHint = 'Video'",
            _ => string.Empty
        };
    }

    private static SqliteConnectionStringBuilder CreateConnectionString(string databasePath)
        => new()
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            DefaultTimeout = 30
        };

    private async Task ExecuteWriteAsync(Func<Task> action)
    {
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await ExecuteWithBusyRetryAsync(action).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<T> ExecuteWriteAsync<T>(Func<Task<T>> action)
    {
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            return await ExecuteWithBusyRetryAsync(action).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private static async Task ExecuteWithBusyRetryAsync(Func<Task> action)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await action().ConfigureAwait(false);
                return;
            }
            catch (SqliteException ex) when (IsBusyOrLocked(ex) && attempt < BusyRetryCount - 1)
            {
                await Task.Delay(GetBusyRetryDelay(attempt)).ConfigureAwait(false);
            }
        }
    }

    private static async Task<T> ExecuteWithBusyRetryAsync<T>(Func<Task<T>> action)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await action().ConfigureAwait(false);
            }
            catch (SqliteException ex) when (IsBusyOrLocked(ex) && attempt < BusyRetryCount - 1)
            {
                await Task.Delay(GetBusyRetryDelay(attempt)).ConfigureAwait(false);
            }
        }
    }

    private static bool IsBusyOrLocked(SqliteException ex)
        => ex.SqliteErrorCode is 5 or 6;

    private static TimeSpan GetBusyRetryDelay(int attempt)
        => TimeSpan.FromMilliseconds(50 * (1 << attempt));

}
