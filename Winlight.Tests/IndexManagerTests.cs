using Dapper;
using Microsoft.Data.Sqlite;
using Winlight.Models;
using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class IndexManagerTests
{
    [Fact]
    public async Task SearchAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        var index = TestFactory.CreateIndex();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => index.SearchAsync("alpha", "All", cancellation.Token));
    }

    [Fact]
    public async Task SearchFilters_ReturnOnlyMatchingTypes()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(TestFactory.SampleResults());

        var filesAndFolders = await index.SearchAsync("alpha", "FilesAndFolders");
        Assert.True(filesAndFolders.Count >= 2);
        Assert.DoesNotContain(filesAndFolders, result => result.TypeHint == "App");

        var images = await index.SearchAsync("holiday", "Image");
        var image = Assert.Single(images);
        Assert.Equal("Image", image.TypeHint);

        var videos = await index.SearchAsync("clip", "Video");
        var video = Assert.Single(videos);
        Assert.Equal("Video", video.TypeHint);

        var apps = await index.SearchAsync("al", "Apps");
        var app = Assert.Single(apps);
        Assert.Equal("App", app.TypeHint);
    }

    [Fact]
    public async Task LikeEscaping_TreatsPercentAsLiteral()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(new[]
        {
            TestFactory.Result("literal-percent", "100% Complete.txt", "File"),
            TestFactory.Result("wildcard-decoy", "100 Percent Complete.txt", "File")
        });

        var results = await index.SearchAsync("100%", "All");

        Assert.Contains(results, result => result.Id == "literal-percent");
        Assert.DoesNotContain(results, result => result.Id == "wildcard-decoy");
    }

    [Fact]
    public async Task FtsSpecialCharacters_DoNotBreakSearch()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(new[] { TestFactory.Result("cpp", "C++ Guide.pdf", "File") });

        var results = await index.SearchAsync("C++", "All");

        Assert.Contains(results, result => result.Id == "cpp");
    }

    [Fact]
    public async Task PathText_ParticipatesInSearch()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(new[]
        {
            new SearchResult
            {
                Id = "path-only",
                Title = "report.txt",
                Subtitle = @"C:\Projects\DeepFolder",
                Path = @"C:\Projects\DeepFolder\report.txt",
                TypeHint = "File",
                Extension = ".txt",
                ParentPath = @"C:\Projects\DeepFolder",
                LastModified = DateTime.UtcNow.Ticks
            }
        });

        var results = await index.SearchAsync("deepfolder", "All");

        Assert.Contains(results, result => result.Id == "path-only");
    }

    [Fact]
    public async Task AcronymAndFuzzyRanking_ImproveDiscovery()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(new[]
        {
            TestFactory.Result("vscode", "Visual Studio Code", "App"),
            TestFactory.Result("visual-doc", "Visual Notes.txt", "File")
        });

        var acronymResults = await index.SearchAsync("vsc", "All");
        Assert.NotEmpty(acronymResults);
        Assert.Equal("vscode", acronymResults[0].Id);

        var fuzzyResults = await index.SearchAsync("vscode", "All");
        Assert.NotEmpty(fuzzyResults);
        Assert.Equal("vscode", fuzzyResults[0].Id);
    }

    [Fact]
    public async Task UsageCount_BoostsRanking()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(new[]
        {
            TestFactory.Result("plain", "notes plain.txt", "File"),
            TestFactory.Result("favored", "notes favored.txt", "File")
        });

        await index.IncrementUsageCountAsync("favored");
        await index.IncrementUsageCountAsync("favored");

        var results = await index.SearchAsync("notes", "All");

        Assert.True(results.Count >= 2);
        Assert.Equal("favored", results[0].Id);
    }

    [Fact]
    public async Task PruneAsync_RemovesUnseenItemsUnlessKept()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(
        [
            TestFactory.Result("stale", "stale.txt", "File"),
            TestFactory.Result("kept", "kept.txt", "File")
        ]);
        var scan = index.BeginScan();
        await index.InsertOrUpdateAsync([TestFactory.Result("seen", "seen.txt", "File")], scan);

        var pruned = await index.PruneAsync(scan, item => item.Id == "kept");

        Assert.Equal(1, pruned);
        Assert.Empty(await index.SearchAsync("stale"));
        Assert.Single(await index.SearchAsync("kept"));
        Assert.Single(await index.SearchAsync("seen"));
    }

    [Fact]
    public async Task Search_AppIndexedAfterManyMatchingFiles_RanksAppFirst()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(Enumerable.Range(0, 3_000).Select(i =>
            TestFactory.ResultAtPath($"file-{i}", $"file{i}.txt", "File", $@"C:\Projects\chrome\src\file{i}.txt")));
        await index.InsertOrUpdateAsync([TestFactory.Result("chrome", "Google Chrome", "App")]);

        var results = await index.SearchAsync("chrome");

        Assert.Equal("chrome", results[0].Id);
    }

    [Fact]
    public async Task Search_MatchInsideWord_IsFoundDespiteLooselyMatchingApp()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(
        [
            TestFactory.Result("invoice", "invoice.pdf", "Document"),
            TestFactory.Result("loose", "Video Editor Classic Edition", "App")
        ]);

        var results = await index.SearchAsync("voice");

        Assert.Equal("invoice", results[0].Id);
    }

    [Fact]
    public async Task InsertOrUpdateAsync_UnchangedItems_WritesNothing()
    {
        var (index, databasePath) = CreateIndexWithPath();
        var items = Enumerable.Range(0, 100).Select(i => TestFactory.Result($"file-{i}", $"file{i}.txt", "File")).ToList();
        await index.InsertOrUpdateAsync(items);
        using var observer = OpenDatabase(databasePath);
        var before = observer.ExecuteScalar<long>("PRAGMA data_version;");

        await index.InsertOrUpdateAsync(items);
        var afterRepeat = observer.ExecuteScalar<long>("PRAGMA data_version;");
        await index.InsertOrUpdateAsync([TestFactory.Result("file-0", "renamed.txt", "File")]);
        var afterChange = observer.ExecuteScalar<long>("PRAGMA data_version;");

        Assert.Equal(before, afterRepeat);
        Assert.NotEqual(afterRepeat, afterChange);
        Assert.Contains(await index.SearchAsync("renamed"), result => result.Id == "file-0");
    }

    [Fact]
    public async Task DeleteTreeAsync_RemovesDescendantsButNotSimilarlyNamedSiblings()
    {
        var index = TestFactory.CreateIndex();
        string[] paths = [@"C:\Work\Docs", @"C:\Work\Docs\alpha.txt", @"C:\Work\Docs\Sub\alpha.txt", @"C:\Work\Docs2\alpha.txt", @"C:\Work\Docs-alpha.txt"];
        await index.InsertOrUpdateAsync(paths.Select(path => TestFactory.ResultAtPath(path, Path.GetFileName(path), "File", path)));

        await index.DeleteTreeAsync(@"C:\Work\Docs");

        var remaining = (await index.SearchAsync("work")).Select(result => result.Path).Order();
        Assert.Equal(new[] { @"C:\Work\Docs-alpha.txt", @"C:\Work\Docs2\alpha.txt" }.Order(), remaining);
    }

    [Fact]
    public async Task Initialize_CorruptDatabase_StartsWithNewIndex()
    {
        var databasePath = Path.Combine(TestFactory.CreateTempDirectory(), "index.db");
        await File.WriteAllTextAsync(databasePath, new string('x', 8192));
        var index = new IndexManager(databasePath);

        index.Initialize();

        await index.InsertOrUpdateAsync(TestFactory.SampleResults());
        Assert.NotEmpty(await index.SearchAsync("alpha"));
    }

    [Fact]
    public async Task Initialize_VersionOneDatabase_KeepsItemsUsageAndSearchThroughCompaction()
    {
        var databasePath = Path.Combine(TestFactory.CreateTempDirectory(), "index.db");
        CreateVersionOneDatabase(databasePath);
        using var index = new IndexManager(databasePath);

        index.Initialize();

        Assert.Equal(3, Assert.Single(await index.SearchAsync("quarterly")).UsageCount);

        // Leave gaps in the keys, then compact: this is what detaches the search table when keys are implicit.
        await index.DeleteTreeAsync(@"C:\Old\first.txt");
        using (var connection = OpenDatabase(databasePath))
        {
            connection.Execute("VACUUM;");
        }

        await index.CompactAsync();
        Assert.Equal(@"C:\Old\quarterly report.txt", Assert.Single(await index.SearchAsync("quarterly")).Path);
        Assert.Empty(await index.SearchAsync("first"));
    }

    [Fact]
    public async Task Search_WhileAnotherConnectionIsWriting_IsNotBlocked()
    {
        var (index, databasePath) = CreateIndexWithPath();
        await index.InsertOrUpdateAsync(TestFactory.SampleResults());
        using var writer = OpenDatabase(databasePath);
        using var transaction = writer.BeginTransaction();
        writer.Execute("UPDATE Items SET UsageCount = 1;", transaction: transaction);

        var results = await index.SearchAsync("alpha").WaitAsync(TimeSpan.FromSeconds(5));

        Assert.NotEmpty(results);
    }

    [Fact]
    public void FtsQueryBuilder_QuotesAndPrefixesTerms()
    {
        var query = SearchText.BuildFtsPrefixQuery("alpha beta");

        Assert.Equal("\"alpha\"* AND \"beta\"*", query);
    }

    [Fact]
    public async Task LargeSyntheticIndex_QueryRemainsBounded()
    {
        var index = TestFactory.CreateIndex();
        var scanId = index.BeginScan();
        var rows = Enumerable.Range(0, 20_000)
            .Select(i => TestFactory.Result($"file-{i}", $"Project File {i:D5}.txt", "File"));

        foreach (var batch in rows.Chunk(1_000))
        {
            await index.InsertOrUpdateAsync(batch, scanId);
        }

        await index.InsertOrUpdateAsync(new[] { TestFactory.Result("target", "Zebra Launch Target.txt", "App") }, scanId);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var results = await index.SearchAsync("zlt", "All");
        stopwatch.Stop();

        Assert.NotEmpty(results);
        Assert.Equal("target", results[0].Id);
        Assert.True(stopwatch.ElapsedMilliseconds < 2_000, $"Synthetic query took too long: {stopwatch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task RepeatedSearch_CompletesQuickly()
    {
        var index = TestFactory.CreateIndex();
        var scanId = index.BeginScan();
        var rows = Enumerable.Range(0, 5_000)
            .Select(i => TestFactory.Result($"file-{i}", $"Project File {i:D5}.txt", "File"));

        foreach (var batch in rows.Chunk(1_000))
        {
            await index.InsertOrUpdateAsync(batch, scanId);
        }

        await index.InsertOrUpdateAsync(new[] { TestFactory.Result("target", "Zebra Launch Target.txt", "App") }, scanId);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            var results = await index.SearchAsync("zlt", "All");
            Assert.NotEmpty(results);
        }

        stopwatch.Stop();
        Assert.True(stopwatch.ElapsedMilliseconds < 500, $"Repeated searches took too long: {stopwatch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task RepeatedSearch_ReusesSingleReadConnection()
    {
        var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(TestFactory.SampleResults());

        for (var i = 0; i < 5; i++)
        {
            await index.SearchAsync("alpha", "All");
        }

        Assert.Equal(1, index.ReadConnectionOpenCount);
    }

    [Fact]
    public async Task BroadMatchQuery_OnLargeIndex_StaysResponsive()
    {
        var index = TestFactory.CreateIndex();
        var scanId = index.BeginScan();
        var rows = Enumerable.Range(0, 40_000)
            .Select(i => TestFactory.Result($"file-{i}", $"Project Document {i:D6} Report.txt", "File"));

        foreach (var batch in rows.Chunk(5_000))
        {
            await index.InsertOrUpdateAsync(batch, scanId);
        }

        await index.SearchAsync("report", "All");

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var results = await index.SearchAsync("report", "All");
        stopwatch.Stop();

        Assert.NotEmpty(results);
        Assert.True(stopwatch.ElapsedMilliseconds < 1_500, $"Broad query on large index took too long: {stopwatch.ElapsedMilliseconds}ms");
    }

    private static (IndexManager Index, string DatabasePath) CreateIndexWithPath()
    {
        var databasePath = Path.Combine(TestFactory.CreateTempDirectory(), "index.db");
        var index = new IndexManager(databasePath);
        index.Initialize();
        return (index, databasePath);
    }

    private static SqliteConnection OpenDatabase(string databasePath)
    {
        var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        connection.Open();
        return connection;
    }

    private static void CreateVersionOneDatabase(string databasePath)
    {
        using var connection = OpenDatabase(databasePath);
        connection.Execute("""
            CREATE TABLE Items (
                Id TEXT PRIMARY KEY, Title TEXT NOT NULL, Subtitle TEXT, Path TEXT NOT NULL, TypeHint TEXT NOT NULL,
                Extension TEXT, ParentPath TEXT, NormalizedTitle TEXT, NormalizedPath TEXT, Acronym TEXT,
                LastModified INTEGER, LastLaunched INTEGER, UsageCount INTEGER DEFAULT 0, LastSeenScanId TEXT);
            CREATE INDEX IX_Items_NormalizedTitle ON Items(NormalizedTitle);
            CREATE INDEX IX_Items_LastSeenScanId ON Items(LastSeenScanId);
            CREATE VIRTUAL TABLE ItemsSearch USING fts5(Title, Subtitle, Path, content='Items', content_rowid='rowid');
            CREATE TRIGGER Items_ai AFTER INSERT ON Items BEGIN
                INSERT INTO ItemsSearch(rowid, Title, Subtitle, Path) VALUES (new.rowid, new.Title, new.Subtitle, new.Path);
            END;
            INSERT INTO Items (Id, Title, Path, TypeHint, UsageCount) VALUES
                ('C:\Old\first.txt', 'first.txt', 'C:\Old\first.txt', 'Document', 0),
                ('C:\Old\quarterly report.txt', 'quarterly report.txt', 'C:\Old\quarterly report.txt', 'Document', 3);
            """);
    }

    [Fact]
    public async Task GetRecentAsync_ReturnsOpenedItemsForTheFilter()
    {
        using var index = TestFactory.CreateIndex();
        await index.InsertOrUpdateAsync(TestFactory.SampleResults());
        await index.IncrementUsageCountAsync("alpha-app");
        await index.IncrementUsageCountAsync("holiday-image");

        Assert.Equal(["alpha-app", "holiday-image"], (await index.GetRecentAsync()).Select(result => result.Id).Order());
        Assert.Equal("holiday-image", Assert.Single(await index.GetRecentAsync("Image")).Id);
    }
}
