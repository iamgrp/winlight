using Dapper;
using Microsoft.Data.Sqlite;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public sealed class IndexManager : ISearchIndex, IDisposable
{
    private const int FallbackCandidateLimit = 500;
    private const int RecentLimit = 7;
    private const int PrunePageSize = 2000;
    private const int DeleteBatchSize = 500;
    private const long CompactionThresholdBytes = 64L * 1024 * 1024;
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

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

    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly SemaphoreSlim _readLock = new(1, 1);
    private SqliteConnection? _readConnection;
    private SqliteConnection? _writeConnection;
    private volatile bool _initialized;
    private volatile bool _corruptionDetected;
    private volatile bool _disposed;

    internal int ReadConnectionOpenCount { get; private set; }

    public IndexManager(string? dbPath = null)
    {
        _databasePath = Path.GetFullPath(string.IsNullOrWhiteSpace(dbPath)
            ? Path.Combine(AppDataPaths.LocalFolder, "index.db")
            : dbPath);
        Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);

        // Connections are long-lived and private: readers must not share a cache with the writer,
        // because shared-cache table locks block searches for as long as a write is running.
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = 30
        }.ConnectionString;
    }

    /// <summary>
    /// True for the database and its -wal/-shm companions, which must never be indexed: every index write
    /// changes them, so indexing them would trigger another write.
    /// </summary>
    public bool OwnsFile(string path) => path.StartsWith(_databasePath, StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var hasWriteLock = _writeLock.Wait(TimeSpan.FromSeconds(3));
        var hasReadLock = _readLock.Wait(TimeSpan.FromSeconds(3));
        if (hasWriteLock)
        {
            _writeConnection?.Dispose();
            _writeLock.Release();
        }

        if (hasReadLock)
        {
            _readConnection?.Dispose();
            _readLock.Release();
        }
    }

    /// <summary>
    /// Creates or upgrades the database. A corrupt database is replaced: everything in it can be rebuilt from disk.
    /// </summary>
    public void Initialize()
    {
        _writeLock.Wait();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_corruptionDetected)
            {
                DeleteDatabase();
            }
            else if (_initialized)
            {
                return;
            }

            try
            {
                IndexSchema.Initialize(GetWriteConnection());
            }
            catch (SqliteException ex) when (IsCorruption(ex))
            {
                Log.Error(ex, "The search index is corrupt and will be rebuilt");
                DeleteDatabase();
                IndexSchema.Initialize(GetWriteConnection());
            }

            _initialized = true;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public IndexScan BeginScan() => new();

    /// <summary>
    /// Adds new items and updates changed ones. Rows that already match are left untouched.
    /// </summary>
    public async Task InsertOrUpdateAsync(IEnumerable<SearchResult> results, IndexScan? scan = null)
    {
        var items = results.Select(IndexItemStorageMapper.PrepareForStorage).ToList();
        if (items.Count == 0)
        {
            return;
        }

        const string sql = """
            INSERT INTO Items (
                Id, Title, Subtitle, Path, TypeHint, Extension, ParentPath,
                NormalizedTitle, NormalizedPath, Acronym, LastModified)
            VALUES (
                @Id, @Title, @Subtitle, @Path, @TypeHint, @Extension, @ParentPath,
                @NormalizedTitle, @NormalizedPath, @Acronym, @LastModified)
            ON CONFLICT(Id) DO UPDATE SET
                Title = excluded.Title,
                Subtitle = excluded.Subtitle,
                Path = excluded.Path,
                TypeHint = excluded.TypeHint,
                Extension = excluded.Extension,
                ParentPath = excluded.ParentPath,
                NormalizedTitle = excluded.NormalizedTitle,
                NormalizedPath = excluded.NormalizedPath,
                Acronym = excluded.Acronym,
                LastModified = excluded.LastModified
            WHERE Items.LastModified IS NOT excluded.LastModified
               OR Items.Title IS NOT excluded.Title
               OR Items.Subtitle IS NOT excluded.Subtitle
               OR Items.Path IS NOT excluded.Path
               OR Items.TypeHint IS NOT excluded.TypeHint
               OR Items.NormalizedTitle IS NOT excluded.NormalizedTitle
               OR Items.NormalizedPath IS NOT excluded.NormalizedPath
               OR Items.Acronym IS NOT excluded.Acronym;
            """;

        await WriteAsync(connection =>
        {
            using var transaction = connection.BeginTransaction();
            connection.Execute(sql, items, transaction);
            transaction.Commit();
            return items.Count;
        }).ConfigureAwait(false);

        if (scan != null)
        {
            foreach (var item in items)
            {
                scan.MarkSeen(item.Id);
            }
        }
    }

    /// <summary>
    /// Deletes rows the scan did not see, unless <paramref name="shouldKeep"/> vouches for them.
    /// The write lock is only held while each batch is deleted.
    /// </summary>
    public Task<int> PruneAsync(
        IndexScan scan,
        Func<SearchResult, bool> shouldKeep,
        bool appsOnly = false,
        CancellationToken cancellationToken = default)
        => Task.Run(
            async () =>
            {
                var removed = 0;
                var lastKey = 0L;
                using var connection = new SqliteConnection(_connectionString);
                connection.Open();

                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var page = connection.Query<StoredItem>($"""
                        SELECT ItemKey, Id, Path, TypeHint
                        FROM Items
                        WHERE ItemKey > @LastKey {(appsOnly ? "AND TypeHint = 'App'" : string.Empty)}
                        ORDER BY ItemKey
                        LIMIT @PageSize;
                        """, new { LastKey = lastKey, PageSize = PrunePageSize }).AsList();
                    if (page.Count == 0)
                    {
                        return removed;
                    }

                    lastKey = page[^1].ItemKey;
                    var staleKeys = page
                        .Where(item => !scan.HasSeen(item.Id)
                            && !shouldKeep(new SearchResult { Id = item.Id, Path = item.Path, TypeHint = item.TypeHint }))
                        .Select(item => item.ItemKey);
                    foreach (var keys in staleKeys.Chunk(DeleteBatchSize))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        removed += await WriteAsync(writer => writer.Execute("DELETE FROM Items WHERE ItemKey IN @Keys;", new { Keys = keys }))
                            .ConfigureAwait(false);
                    }
                }
            },
            cancellationToken);

    /// <summary>
    /// Truncates the write-ahead log and returns unused space to the disk once enough of it has built up.
    /// </summary>
    public Task CompactAsync()
        => WriteAsync(connection =>
        {
            var pageSize = connection.ExecuteScalar<long>("PRAGMA page_size;");
            var pageCount = connection.ExecuteScalar<long>("PRAGMA page_count;");
            var freePages = connection.ExecuteScalar<long>("PRAGMA freelist_count;");
            if (freePages * pageSize >= CompactionThresholdBytes && freePages * 4 >= pageCount)
            {
                Log.Information("Compacting the search index; {FreeMegabytes} MB is unused", freePages * pageSize / (1024 * 1024));
                connection.Execute("INSERT INTO ItemsSearch(ItemsSearch) VALUES('optimize');", commandTimeout: 0);
                connection.Execute("VACUUM;", commandTimeout: 0);
            }

            connection.Execute("PRAGMA wal_checkpoint(TRUNCATE);", commandTimeout: 0);
            return 0;
        });

    public Task IncrementUsageCountAsync(string id)
        => WriteAsync(connection => connection.Execute("""
            UPDATE Items
            SET UsageCount = COALESCE(UsageCount, 0) + 1,
                LastLaunched = @Now
            WHERE Id = @Id;
            """, new { Id = id, Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() }));

    public Task DeleteTreeAsync(string path) => DeleteTreesAsync([path]);

    /// <summary>
    /// Deletes each path and everything below it. Ids are full paths, so a range over the unique Id index finds
    /// descendants without scanning the table.
    /// </summary>
    public Task DeleteTreesAsync(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0)
        {
            return Task.CompletedTask;
        }

        var ranges = paths.Select(path =>
        {
            var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return new
            {
                Path = path,
                From = trimmed + Path.DirectorySeparatorChar,
                To = trimmed + (char)(Path.DirectorySeparatorChar + 1)
            };
        }).ToList();

        return WriteAsync(connection =>
        {
            using var transaction = connection.BeginTransaction();
            var removed = connection.Execute("DELETE FROM Items WHERE Id = @Path;", ranges, transaction);
            removed += connection.Execute("DELETE FROM Items WHERE Id >= @From AND Id < @To;", ranges, transaction);
            transaction.Commit();
            return removed;
        });
    }

    public Task<List<SearchResult>> SearchAsync(string query, string filter = "All", CancellationToken cancellationToken = default)
        => Task.Run(() => SearchCoreAsync(query, filter, cancellationToken), cancellationToken);

    public Task<List<SearchResult>> GetRecentAsync(string filter = "All", CancellationToken cancellationToken = default)
        => Task.Run(
            async () =>
            {
                if (!_initialized || _disposed)
                {
                    return [];
                }

                try
                {
                    var recent = await QueryAsync(IndexCandidateQuery.CreateRecent(filter, RecentLimit), cancellationToken).ConfigureAwait(false);
                    return recent.ToList();
                }
                catch (SqliteException ex)
                {
                    NoteCorruption(ex);
                    Log.Warning(ex, "Failed to read recent items");
                    return [];
                }
            },
            cancellationToken);

    private async Task<List<SearchResult>> SearchCoreAsync(string query, string filter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_initialized || _disposed || string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        try
        {
            var normalizedQuery = SearchText.Normalize(query);
            var queryTokens = SearchText.Tokenize(normalizedQuery);

            if (normalizedQuery.Length > 0)
            {
                var indexed = IndexCandidateQuery.CreateIndexed(normalizedQuery, filter);
                var candidates = await QueryAsync(indexed, cancellationToken).ConfigureAwait(false);
                var ranked = Rank(candidates, query, normalizedQuery, queryTokens, cancellationToken, out var hasDirectMatch);
                if (hasDirectMatch)
                {
                    return ranked;
                }
            }

            // Nothing matched by word or prefix, so look for the text anywhere in a name or path.
            var fallback = IndexCandidateQuery.CreateFallback(query, filter, FallbackCandidateLimit);
            var fallbackCandidates = await QueryAsync(fallback, cancellationToken).ConfigureAwait(false);
            return Rank(fallbackCandidates, query, normalizedQuery, queryTokens, cancellationToken, out _);
        }
        catch (SqliteException ex)
        {
            NoteCorruption(ex);
            Log.Warning(ex, "Search failed");
            return [];
        }
    }

    private static List<SearchResult> Rank(
        IReadOnlyList<SearchResult> candidates,
        string query,
        string normalizedQuery,
        string[] queryTokens,
        CancellationToken cancellationToken,
        out bool hasDirectMatch)
    {
        hasDirectMatch = false;
        var matches = new List<SearchResult>();
        foreach (var result in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Score = SearchRanker.Score(result, query, normalizedQuery, queryTokens, out var isDirectMatch);
            if (result.Score > 0)
            {
                matches.Add(result);
                hasDirectMatch |= isDirectMatch;
            }
        }

        return matches
            .OrderByDescending(result => result.Score)
            .ThenBy(result => result.Title, StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();
    }

    private async Task<List<SearchResult>> QueryAsync(IndexCandidateQuery query, CancellationToken cancellationToken)
    {
        await _readLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var sql = $"SELECT {SearchResultColumns} FROM Items i {query.Clauses}";
            return GetReadConnection().Query<SearchResult>(sql, query).AsList();
        }
        finally
        {
            _readLock.Release();
        }
    }

    private SqliteConnection GetReadConnection()
    {
        if (_readConnection == null)
        {
            _readConnection = OpenConnection("PRAGMA temp_store = MEMORY; PRAGMA cache_size = -16384; PRAGMA mmap_size = 268435456;");
            ReadConnectionOpenCount++;
        }

        return _readConnection;
    }

    // synchronous=NORMAL cannot corrupt a WAL database; a power cut can only lose the newest index updates.
    private SqliteConnection GetWriteConnection()
        => _writeConnection ??= OpenConnection("PRAGMA synchronous = NORMAL; PRAGMA temp_store = MEMORY; PRAGMA journal_size_limit = 16777216;");

    private SqliteConnection OpenConnection(string pragmas)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            connection.Execute(pragmas);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Runs a write on a background thread. SQLite calls are synchronous even through async APIs,
    /// so running them inline would block the caller, which may be the UI thread.
    /// </summary>
    private Task<T> WriteAsync<T>(Func<SqliteConnection, T> action)
        => Task.Run(async () =>
        {
            await _writeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return action(GetWriteConnection());
            }
            catch (SqliteException ex)
            {
                NoteCorruption(ex);
                throw;
            }
            finally
            {
                _writeLock.Release();
            }
        });

    private void NoteCorruption(SqliteException ex)
    {
        if (IsCorruption(ex))
        {
            _corruptionDetected = true;
        }
    }

    internal static bool IsCorruption(SqliteException ex)
        => ex.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase;

    private void DeleteDatabase()
    {
        _initialized = false;
        _readLock.Wait();
        try
        {
            _writeConnection?.Dispose();
            _writeConnection = null;
            _readConnection?.Dispose();
            _readConnection = null;
            foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
            {
                File.Delete(_databasePath + suffix);
            }

            _corruptionDetected = false;
        }
        finally
        {
            _readLock.Release();
        }
    }

    private sealed class StoredItem
    {
        public long ItemKey { get; init; }

        public string Id { get; init; } = string.Empty;

        public string Path { get; init; } = string.Empty;

        public string TypeHint { get; init; } = string.Empty;
    }
}
