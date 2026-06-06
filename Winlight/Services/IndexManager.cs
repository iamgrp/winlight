using Microsoft.Data.Sqlite;
using Dapper;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public class IndexManager
{
    private const int CandidateLimit = 500;
    private readonly string _dbPath;
    private readonly string _connectionString;

    public IndexManager(string? dbPath = null)
    {
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appFolder = Path.Combine(appData, "Winlight");
            Directory.CreateDirectory(appFolder);
            _dbPath = Path.Combine(appFolder, "index.db");
        }
        else
        {
            var folder = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                Directory.CreateDirectory(folder);
            }

            _dbPath = dbPath;
        }

        _connectionString = new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString();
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
        var items = results.Select(result => PrepareForStorage(result, scanId)).ToList();
        if (items.Count == 0)
        {
            return;
        }

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();

        const string sql = @"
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
        ";

        await connection.ExecuteAsync(sql, items, transaction);
        transaction.Commit();
    }

    public async Task<int> PruneMissingFromScanAsync(string scanId, int batchSize = 1000)
    {
        var removed = 0;

        while (true)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var candidates = (await connection.QueryAsync<SearchResult>(@"
                SELECT Id, Path
                FROM Items
                WHERE LastSeenScanId IS NULL OR LastSeenScanId <> @ScanId
                LIMIT @BatchSize;
            ", new { ScanId = scanId, BatchSize = batchSize })).ToList();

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

            using var transaction = connection.BeginTransaction();
            if (missingIds.Count > 0)
            {
                removed += await connection.ExecuteAsync("DELETE FROM Items WHERE Id IN @Ids;", new { Ids = missingIds }, transaction);
            }

            if (existingIds.Count > 0)
            {
                await connection.ExecuteAsync("UPDATE Items SET LastSeenScanId = @ScanId WHERE Id IN @Ids;", new { ScanId = scanId, Ids = existingIds }, transaction);
            }

            transaction.Commit();
        }
    }

    public async Task<List<SearchResult>> SearchAsync(string query, string filter = "All")
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<SearchResult>();
        }

        try
        {
            var candidates = await QueryCandidatesAsync(query, filter);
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
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        const string sql = @"
            UPDATE Items
            SET UsageCount = COALESCE(UsageCount, 0) + 1,
                LastLaunched = @Now
            WHERE Id = @Id;
        ";

        await connection.ExecuteAsync(sql, new { Id = id, Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
    }

    public async Task DeleteAsync(string id)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync("DELETE FROM Items WHERE Id = @Id;", new { Id = id });
    }

    public async Task DeleteTreeAsync(string path)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var prefix = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        await connection.ExecuteAsync(@"
            DELETE FROM Items
            WHERE Id = @Path
               OR Path = @Path
               OR Path LIKE @Prefix ESCAPE '\';
        ", new
        {
            Path = path,
            Prefix = SearchText.EscapeLike(prefix) + "%"
        });
    }

    private async Task<List<SearchResult>> QueryCandidatesAsync(string query, string filter)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var normalizedQuery = SearchText.Normalize(query);
        var escapedNormalized = SearchText.EscapeLike(normalizedQuery);
        var escapedRaw = SearchText.EscapeLike(query.Trim());
        var ftsQuery = SearchText.BuildFtsPrefixQuery(normalizedQuery);
        var shouldUseFts = SearchText.IsSimpleFtsQuery(normalizedQuery) && !string.IsNullOrWhiteSpace(ftsQuery);
        var clauses = new List<string>
        {
            "i.NormalizedTitle = @NormalizedQuery",
            "i.NormalizedTitle LIKE @PrefixQuery ESCAPE '\\'",
            "i.Acronym LIKE @PrefixQuery ESCAPE '\\'"
        };

        if (shouldUseFts)
        {
            clauses.Add("i.rowid IN (SELECT rowid FROM ItemsSearch WHERE ItemsSearch MATCH @FtsQuery)");
        }

        if (normalizedQuery.Length >= 3)
        {
            clauses.Add("i.NormalizedTitle LIKE @ContainsQuery ESCAPE '\\'");
            clauses.Add("i.NormalizedTitle LIKE @FirstCharacterQuery ESCAPE '\\'");
        }

        if (normalizedQuery.Length >= 4)
        {
            clauses.Add("i.NormalizedPath LIKE @ContainsQuery ESCAPE '\\'");
        }

        if (query.Any(character => !char.IsLetterOrDigit(character) && !char.IsWhiteSpace(character)))
        {
            clauses.Add("i.Title LIKE @RawContainsQuery ESCAPE '\\'");
            if (query.Length >= 4)
            {
                clauses.Add("i.Path LIKE @RawContainsQuery ESCAPE '\\'");
            }
        }

        var filterClause = GetFilterClause(filter);
        var sql = $@"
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
            WHERE ({string.Join(" OR ", clauses)})
              {filterClause}
            LIMIT @CandidateLimit;
        ";

        var results = await connection.QueryAsync<SearchResult>(sql, new
        {
            NormalizedQuery = normalizedQuery,
            PrefixQuery = escapedNormalized + "%",
            ContainsQuery = "%" + escapedNormalized + "%",
            FirstCharacterQuery = SearchText.EscapeLike(normalizedQuery[..1]) + "%",
            RawContainsQuery = "%" + escapedRaw + "%",
            FtsQuery = ftsQuery,
            CandidateLimit
        });

        return results.ToList();
    }

    private static SearchResult PrepareForStorage(SearchResult result, string? scanId)
    {
        var normalizedTitle = SearchText.Normalize(result.Title);
        var normalizedPath = SearchText.Normalize(result.Path);
        return new SearchResult
        {
            Id = result.Id,
            Title = result.Title,
            Subtitle = result.Subtitle,
            Path = result.Path,
            TypeHint = result.TypeHint,
            Extension = result.Extension,
            ParentPath = result.ParentPath,
            NormalizedTitle = normalizedTitle,
            NormalizedPath = normalizedPath,
            Acronym = SearchText.BuildAcronym(result.Title),
            LastModified = result.LastModified,
            LastLaunched = result.LastLaunched,
            UsageCount = result.UsageCount,
            LastSeenScanId = scanId
        };
    }

    private static bool PathStillExists(string path)
    {
        return File.Exists(path) || Directory.Exists(path);
    }

    public static string BuildFtsPrefixQuery(string query)
    {
        return SearchText.BuildFtsPrefixQuery(query);
    }

    public static string EscapeLike(string value)
    {
        return SearchText.EscapeLike(value);
    }

    public static string NormalizeSearchText(string value)
    {
        return SearchText.Normalize(value);
    }

    public static string BuildAcronym(string value)
    {
        return SearchText.BuildAcronym(value);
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
