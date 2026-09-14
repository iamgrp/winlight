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
    public async Task StaleScanPruning_WhenRootsScoped_OnlyPrunesWithinScannedRoots()
    {
        var index = TestFactory.CreateIndex();
        var scannedRoot = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        var otherRoot = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scannedRoot);
        Directory.CreateDirectory(otherRoot);
        var scannedPath = Path.Combine(scannedRoot, "scanned.txt");
        var otherPath = Path.Combine(otherRoot, "other.txt");
        await File.WriteAllTextAsync(scannedPath, "scanned");
        await File.WriteAllTextAsync(otherPath, "other");

        var oldScan = index.BeginScan();
        await index.InsertOrUpdateAsync(new[]
        {
            TestFactory.ResultAtPath("scanned", "scanned.txt", "File", scannedPath),
            TestFactory.ResultAtPath("other", "other.txt", "File", otherPath)
        }, oldScan);

        var newScan = index.BeginScan();
        var pruned = await index.PruneMissingFromScanAsync(newScan, [scannedRoot]);

        Assert.Equal(0, pruned);

        var otherResults = await index.SearchAsync("other", "All");
        Assert.Contains(otherResults, result => result.Id == "other");
    }

    [Fact]
    public async Task StaleScanPruning_RemovesDeletedPaths()
    {
        var index = TestFactory.CreateIndex();
        var root = Path.Combine(Path.GetTempPath(), "Winlight.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var existingPath = Path.Combine(root, "existing.txt");
        await File.WriteAllTextAsync(existingPath, "existing");

        var oldScan = index.BeginScan();
        await index.InsertOrUpdateAsync(new[]
        {
            TestFactory.ResultAtPath("missing", "missing.txt", "File", @"C:\DefinitelyMissing\missing.txt"),
            TestFactory.ResultAtPath("existing", "existing.txt", "File", existingPath)
        }, oldScan);

        var newScan = index.BeginScan();
        var pruned = await index.PruneMissingFromScanAsync(newScan);

        Assert.Equal(1, pruned);

        var missingResults = await index.SearchAsync("missing", "All");
        Assert.DoesNotContain(missingResults, result => result.Id == "missing");

        var existingResults = await index.SearchAsync("existing", "All");
        Assert.Contains(existingResults, result => result.Id == "existing");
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
}
