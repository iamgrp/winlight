using Microsoft.Data.Sqlite;
using Dapper;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public sealed class IndexManager : ISearchIndex
{
    private const int CandidateLimit = 500;
    private readonly string _connectionString;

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

        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
    }

    public void Initialize()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        IndexSchema.Initialize(connection);
    }

    public string BeginScan() => Guid.NewGuid().ToString("N");

    public Task InsertOrUpdateAsync(IEnumerable<SearchResult> results)
    {
        return InsertOrUpdateAsync(results, scanId: null);
    }

    public async Task InsertOrUpdateAsync(IEnumerable<SearchResult> results, string? scanId)
    {
        var items = results.Select(result => IndexItemStorageMapper.PrepareForStorage(result, scanId)).ToList();
        if (items.Count == 0)
        {
            return;
        }

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction();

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
        transaction.Commit();
    }

    public async Task<int> PruneMissingFromScanAsync(string scanId, int batchSize = 1000)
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
            foreach (var candidate in candidates)
            {
                if (PathStillExists(candidate.Path))
                {
                    existingIds.Add(candidate.Id);
                }
                else
                {
                    missingIds.Add(candidate.Id);
                }
            }

            await using var transaction = connection.BeginTransaction();
            if (missingIds.Count > 0)
            {
                removed += await connection.ExecuteAsync("DELETE FROM Items WHERE Id IN @Ids;", new { Ids = missingIds }, transaction).ConfigureAwait(false);
            }

            if (existingIds.Count > 0)
            {
                await connection.ExecuteAsync("UPDATE Items SET LastSeenScanId = @ScanId WHERE Id IN @Ids;", new { ScanId = scanId, Ids = existingIds }, transaction).ConfigureAwait(false);
            }

            transaction.Commit();
        }
    }

    public async Task<List<SearchResult>> SearchAsync(string query, string filter = "All")
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        try
        {
            var candidates = await QueryCandidatesAsync(query, filter).ConfigureAwait(false);
            var normalizedQuery = SearchText.Normalize(query);
            var queryTokens = SearchText.Tokenize(normalizedQuery);

            return candidates
                .Select(result =>
                {
                    result.Score = SearchRanker.Score(result, query, normalizedQuery, queryTokens);
                    return result;
                })
                .Where(result => result.Score > 0)
                .OrderByDescending(result => result.Score)
                .ThenBy(result => result.Title, StringComparer.OrdinalIgnoreCase)
                .Take(20)
                .ToList();
        }
        catch (SqliteException ex)
        {
            Log.Warning(ex, "Search failed for query {Query}", query);
            return new List<SearchResult>();
        }
    }

    public async Task IncrementUsageCountAsync(string id)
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

    public async Task DeleteTreeAsync(string path)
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

    private async Task<List<SearchResult>> QueryCandidatesAsync(string query, string filter)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);

        var candidateQuery = IndexCandidateQuery.Create(query, CandidateLimit);
        var filterClause = GetFilterClause(filter);
        var sql = $"""

                               SELECT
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
                               FROM Items i
                               WHERE ({candidateQuery.WhereClause})
                                 {filterClause}
                               LIMIT @CandidateLimit;

                   """;

        var results = await connection.QueryAsync<SearchResult>(sql, candidateQuery).ConfigureAwait(false);

        return results.ToList();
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

}
