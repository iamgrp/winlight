using Microsoft.Data.Sqlite;
using Dapper;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using System;
using Winlight.Models;
using System.Linq;

namespace Winlight.Services;

public class IndexManager
{
    private readonly string _dbPath;
    private readonly string _connectionString;

    public IndexManager()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appFolder = Path.Combine(appData, "Winlight");
        Directory.CreateDirectory(appFolder);
        _dbPath = Path.Combine(appFolder, "index.db");
        _connectionString = $"Data Source={_dbPath}";
    }

    public void Initialize()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        connection.Execute("PRAGMA journal_mode = 'wal';");

        var createTableSql = @"
            CREATE TABLE IF NOT EXISTS Items (
                Id TEXT PRIMARY KEY,
                Title TEXT NOT NULL,
                Subtitle TEXT,
                Path TEXT NOT NULL,
                TypeHint TEXT NOT NULL,
                Extension TEXT,
                ParentPath TEXT,
                LastModified INTEGER,
                LastLaunched INTEGER,
                UsageCount INTEGER DEFAULT 0
            );
            
            CREATE VIRTUAL TABLE IF NOT EXISTS ItemsSearch USING fts5(
                Title,
                Subtitle,
                content='Items',
                content_rowid='rowid'
            );
            
            -- Trigger to keep FTS table in sync
            CREATE TRIGGER IF NOT EXISTS Items_ai AFTER INSERT ON Items BEGIN
                INSERT INTO ItemsSearch(rowid, Title, Subtitle) VALUES (new.rowid, new.Title, new.Subtitle);
            END;
            
            CREATE TRIGGER IF NOT EXISTS Items_ad AFTER DELETE ON Items BEGIN
                INSERT INTO ItemsSearch(ItemsSearch, rowid, Title, Subtitle) VALUES ('delete', old.rowid, old.Title, old.Subtitle);
            END;
            
            CREATE TRIGGER IF NOT EXISTS Items_au AFTER UPDATE ON Items BEGIN
                INSERT INTO ItemsSearch(ItemsSearch, rowid, Title, Subtitle) VALUES ('delete', old.rowid, old.Title, old.Subtitle);
                INSERT INTO ItemsSearch(rowid, Title, Subtitle) VALUES (new.rowid, new.Title, new.Subtitle);
            END;
        ";
        connection.Execute(createTableSql);
    }

    public async Task InsertOrUpdateAsync(IEnumerable<SearchResult> results)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();
        
        var sql = @"
            INSERT INTO Items (Id, Title, Subtitle, Path, TypeHint)
            VALUES (@Id, @Title, @Subtitle, @Path, @TypeHint)
            ON CONFLICT(Id) DO UPDATE SET
                Title=excluded.Title,
                Subtitle=excluded.Subtitle,
                Path=excluded.Path,
                TypeHint=excluded.TypeHint;
        ";
        
        await connection.ExecuteAsync(sql, results, transaction);
        transaction.Commit();
    }

    public async Task<List<SearchResult>> SearchAsync(string query, string filter = "All")
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        
        // Escape quotes and use FTS5 prefix search syntax for phrases: "query"*
        var cleanQuery = query.Replace("\"", "");
        var searchPattern = "\"" + cleanQuery + "\"*";
        var sql = @"
            SELECT i.Id, i.Title, i.Subtitle, i.Path, i.TypeHint
            FROM Items i
            JOIN ItemsSearch s ON i.rowid = s.rowid
            WHERE ItemsSearch MATCH @Query
            ORDER BY 
                CASE WHEN i.Title LIKE @ExactQuery THEN 1 
                     WHEN i.Title LIKE @LikeQuery THEN 2
                     ELSE 3 END,
                rank - (i.UsageCount * 0.5) ASC
            LIMIT 20;
        ";
        
        if (filter != "All")
        {
             sql = @"
                SELECT i.Id, i.Title, i.Subtitle, i.Path, i.TypeHint
                FROM Items i
                JOIN ItemsSearch s ON i.rowid = s.rowid
                WHERE ItemsSearch MATCH @Query
                  AND i.TypeHint = @Filter
                ORDER BY 
                    CASE WHEN i.Title LIKE @ExactQuery THEN 1 
                         WHEN i.Title LIKE @LikeQuery THEN 2
                         ELSE 3 END,
                    rank - (i.UsageCount * 0.5) ASC
                LIMIT 20;
            ";
        }
        
        var results = await connection.QueryAsync<SearchResult>(sql, new { 
            Query = searchPattern, 
            LikeQuery = query + "%",
            ExactQuery = query,
            Filter = filter
        });
        
        return results.ToList();
    }

    public async Task IncrementUsageCountAsync(string id)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        
        var sql = @"
            UPDATE Items
            SET UsageCount = UsageCount + 1,
                LastLaunched = @Now
            WHERE Id = @Id;
        ";
        
        await connection.ExecuteAsync(sql, new { Id = id, Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
    }

    public async Task DeleteAsync(string id)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var sql = "DELETE FROM Items WHERE Id = @Id;";
        await connection.ExecuteAsync(sql, new { Id = id });
    }
}
