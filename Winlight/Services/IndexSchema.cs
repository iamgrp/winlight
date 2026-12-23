using Dapper;
using Microsoft.Data.Sqlite;

namespace Winlight.Services;

internal static class IndexSchema
{
    /// <summary>
    /// Version 2 gives Items an explicit integer key. The full-text table refers to rows by that key, and
    /// SQLite may renumber implicit rowids during VACUUM, which would silently detach the two tables.
    /// </summary>
    internal const int CurrentVersion = 2;

    private const string ItemsTableDefinition = """
        (
            ItemKey INTEGER PRIMARY KEY,
            Id TEXT NOT NULL UNIQUE,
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
            UsageCount INTEGER DEFAULT 0
        )
        """;

    public static void Initialize(SqliteConnection connection)
    {
        connection.Execute("PRAGMA journal_mode = 'wal';");

        if (connection.ExecuteScalar<long>("PRAGMA user_version;") >= CurrentVersion)
        {
            return;
        }

        using var transaction = connection.BeginTransaction();
        var hasLegacyItems = connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Items';",
            transaction: transaction) > 0;

        if (hasLegacyItems)
        {
            MigrateLegacyItems(connection, transaction);
        }
        else
        {
            connection.Execute($"CREATE TABLE Items {ItemsTableDefinition};", transaction: transaction);
        }

        CreateIndexes(connection, transaction);
        CreateFullTextIndex(connection, transaction, rebuild: hasLegacyItems);
        connection.Execute($"PRAGMA user_version = {CurrentVersion};", transaction: transaction);
        transaction.Commit();
    }

    private static void MigrateLegacyItems(SqliteConnection connection, SqliteTransaction transaction)
    {
        connection.CreateFunction("winlight_normalize", (string? value) => SearchText.Normalize(value ?? string.Empty), isDeterministic: true);
        connection.CreateFunction("winlight_acronym", (string? value) => SearchText.BuildAcronym(value ?? string.Empty), isDeterministic: true);

        foreach (var trigger in new[] { "Items_ai", "Items_ad", "Items_au" })
        {
            connection.Execute($"DROP TRIGGER IF EXISTS {trigger};", transaction: transaction);
        }

        connection.Execute("DROP TABLE IF EXISTS ItemsSearch;", transaction: transaction);

        var columns = connection
            .Query<string>("SELECT name FROM pragma_table_info('Items');", transaction: transaction)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Column(string name) => columns.Contains(name) ? name : "NULL";

        connection.Execute($"CREATE TABLE ItemsMigrated {ItemsTableDefinition};", transaction: transaction);
        connection.Execute($"""
            INSERT INTO ItemsMigrated (
                Id, Title, Subtitle, Path, TypeHint, Extension, ParentPath,
                NormalizedTitle, NormalizedPath, Acronym, LastModified, LastLaunched, UsageCount)
            SELECT
                Id, Title, {Column("Subtitle")}, Path, TypeHint, {Column("Extension")}, {Column("ParentPath")},
                COALESCE(NULLIF({Column("NormalizedTitle")}, ''), winlight_normalize(Title)),
                COALESCE(NULLIF({Column("NormalizedPath")}, ''), winlight_normalize(Path)),
                COALESCE({Column("Acronym")}, winlight_acronym(Title)),
                {Column("LastModified")}, {Column("LastLaunched")}, COALESCE({Column("UsageCount")}, 0)
            FROM Items
            WHERE Id IS NOT NULL;
            """, transaction: transaction, commandTimeout: 0);
        connection.Execute("DROP TABLE Items;", transaction: transaction, commandTimeout: 0);
        connection.Execute("ALTER TABLE ItemsMigrated RENAME TO Items;", transaction: transaction);
    }

    private static void CreateIndexes(SqliteConnection connection, SqliteTransaction transaction)
    {
        connection.Execute("""
            CREATE INDEX IX_Items_NormalizedTitle ON Items(NormalizedTitle);
            CREATE INDEX IX_Items_Acronym ON Items(Acronym);
            CREATE INDEX IX_Items_Type_NormalizedTitle ON Items(TypeHint, NormalizedTitle);
            CREATE INDEX IX_Items_Used ON Items(UsageCount) WHERE UsageCount > 0;
            """, transaction: transaction, commandTimeout: 0);
    }

    private static void CreateFullTextIndex(SqliteConnection connection, SqliteTransaction transaction, bool rebuild)
    {
        connection.Execute("""
            CREATE VIRTUAL TABLE ItemsSearch USING fts5(
                Title,
                Path,
                content='Items',
                content_rowid='ItemKey'
            );

            CREATE TRIGGER Items_ai AFTER INSERT ON Items BEGIN
                INSERT INTO ItemsSearch(rowid, Title, Path) VALUES (new.ItemKey, new.Title, new.Path);
            END;

            CREATE TRIGGER Items_ad AFTER DELETE ON Items BEGIN
                INSERT INTO ItemsSearch(ItemsSearch, rowid, Title, Path) VALUES ('delete', old.ItemKey, old.Title, old.Path);
            END;

            CREATE TRIGGER Items_au AFTER UPDATE ON Items
            WHEN old.Title IS NOT new.Title OR old.Path IS NOT new.Path
            BEGIN
                INSERT INTO ItemsSearch(ItemsSearch, rowid, Title, Path) VALUES ('delete', old.ItemKey, old.Title, old.Path);
                INSERT INTO ItemsSearch(rowid, Title, Path) VALUES (new.ItemKey, new.Title, new.Path);
            END;
            """, transaction: transaction);

        if (rebuild)
        {
            connection.Execute("INSERT INTO ItemsSearch(ItemsSearch) VALUES('rebuild');", transaction: transaction, commandTimeout: 0);
        }
    }
}
