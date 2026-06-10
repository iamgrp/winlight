using Dapper;
using Microsoft.Data.Sqlite;
using Winlight.Models;

namespace Winlight.Services;

internal static class IndexSchema
{
    public static void Initialize(SqliteConnection connection)
    {
        connection.Execute("PRAGMA journal_mode = 'wal';");
        connection.Execute("PRAGMA busy_timeout = 30000;");

        connection.Execute("""
                                       CREATE TABLE IF NOT EXISTS Items (
                                           Id TEXT PRIMARY KEY,
                                           Title TEXT NOT NULL,
                                           Subtitle TEXT,
                                           Path TEXT NOT NULL,
                                           TypeHint TEXT NOT NULL,
                                           Extension TEXT,
                                           ParentPath TEXT,
                                           NormalizedTitle TEXT,
                                           NormalizedPath TEXT,
                                           Acronym TEXT,
                                           LastModified INTEGER,
                                           LastLaunched INTEGER,
                                           UsageCount INTEGER DEFAULT 0,
                                           LastSeenScanId TEXT
                                       );

                           """);

        EnsureColumn(connection, "Extension", "TEXT");
        EnsureColumn(connection, "ParentPath", "TEXT");
        EnsureColumn(connection, "NormalizedTitle", "TEXT");
        EnsureColumn(connection, "NormalizedPath", "TEXT");
        EnsureColumn(connection, "Acronym", "TEXT");
        EnsureColumn(connection, "LastModified", "INTEGER");
        EnsureColumn(connection, "LastLaunched", "INTEGER");
        EnsureColumn(connection, "UsageCount", "INTEGER DEFAULT 0");
        EnsureColumn(connection, "LastSeenScanId", "TEXT");

        connection.Execute("CREATE INDEX IF NOT EXISTS IX_Items_NormalizedTitle ON Items(NormalizedTitle);");
        connection.Execute("CREATE INDEX IF NOT EXISTS IX_Items_Acronym ON Items(Acronym);");
        connection.Execute("CREATE INDEX IF NOT EXISTS IX_Items_Type_NormalizedTitle ON Items(TypeHint, NormalizedTitle);");
        connection.Execute("CREATE INDEX IF NOT EXISTS IX_Items_LastSeenScanId ON Items(LastSeenScanId);");
        connection.Execute("CREATE INDEX IF NOT EXISTS IX_Items_LastModified ON Items(LastModified);");

        EnsureSearchMetadata(connection);
        EnsureFtsTable(connection);
    }

    private static void EnsureColumn(SqliteConnection connection, string columnName, string columnType)
    {
        var columns = connection.Query<string>("SELECT name FROM pragma_table_info('Items');").ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!columns.Contains(columnName))
        {
            connection.Execute($"ALTER TABLE Items ADD COLUMN {columnName} {columnType};");
        }
    }

    private static void EnsureSearchMetadata(SqliteConnection connection)
    {
        var rows = connection.Query<SearchResult>("""
                                                              SELECT Id, Title, Path
                                                              FROM Items
                                                              WHERE NormalizedTitle IS NULL
                                                                 OR NormalizedTitle = ''
                                                                 OR NormalizedPath IS NULL
                                                                 OR NormalizedPath = ''
                                                                 OR Acronym IS NULL;
                                                  """);

        foreach (var row in rows)
        {
            connection.Execute("""
                                               UPDATE Items
                                               SET NormalizedTitle = @NormalizedTitle,
                                                   NormalizedPath = @NormalizedPath,
                                                   Acronym = @Acronym
                                               WHERE Id = @Id;
                               """, new
            {
                row.Id,
                NormalizedTitle = SearchText.Normalize(row.Title),
                NormalizedPath = SearchText.Normalize(row.Path),
                Acronym = SearchText.BuildAcronym(row.Title)
            });
        }
    }

    private static void EnsureFtsTable(SqliteConnection connection)
    {
        connection.Execute("DROP TRIGGER IF EXISTS Items_ai;");
        connection.Execute("DROP TRIGGER IF EXISTS Items_ad;");
        connection.Execute("DROP TRIGGER IF EXISTS Items_au;");

        var columns = connection.Query<string>("SELECT name FROM pragma_table_info('ItemsSearch');").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shouldRebuild = columns.Count == 0 || !columns.Contains("Path");
        if (!columns.Contains("Path"))
        {
            connection.Execute("DROP TABLE IF EXISTS ItemsSearch;");
        }

        connection.Execute("""
                                       CREATE VIRTUAL TABLE IF NOT EXISTS ItemsSearch USING fts5(
                                           Title,
                                           Subtitle,
                                           Path,
                                           content='Items',
                                           content_rowid='rowid'
                                       );
                           """);

        connection.Execute("""
                                       CREATE TRIGGER IF NOT EXISTS Items_ai AFTER INSERT ON Items BEGIN
                                           INSERT INTO ItemsSearch(rowid, Title, Subtitle, Path) VALUES (new.rowid, new.Title, new.Subtitle, new.Path);
                                       END;

                                       CREATE TRIGGER IF NOT EXISTS Items_ad AFTER DELETE ON Items BEGIN
                                           INSERT INTO ItemsSearch(ItemsSearch, rowid, Title, Subtitle, Path) VALUES ('delete', old.rowid, old.Title, old.Subtitle, old.Path);
                                       END;

                                       CREATE TRIGGER IF NOT EXISTS Items_au AFTER UPDATE ON Items BEGIN
                                           INSERT INTO ItemsSearch(ItemsSearch, rowid, Title, Subtitle, Path) VALUES ('delete', old.rowid, old.Title, old.Subtitle, old.Path);
                                           INSERT INTO ItemsSearch(rowid, Title, Subtitle, Path) VALUES (new.rowid, new.Title, new.Subtitle, new.Path);
                                       END;

                           """);

        if (shouldRebuild)
        {
            connection.Execute("INSERT INTO ItemsSearch(ItemsSearch) VALUES('rebuild');");
        }
    }
}
