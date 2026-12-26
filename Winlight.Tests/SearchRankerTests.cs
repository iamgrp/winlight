using Winlight.Models;
using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class SearchRankerTests
{
    [Fact]
    public void Score_ExactTitleMatch_RanksHighest()
    {
        var exact = CreateResult("exact", "Alpha Notes", normalizedTitle: "alpha notes");
        var partial = CreateResult("partial", "Alpha Notes Draft", normalizedTitle: "alpha notes draft");

        var exactScore = Score(exact, "Alpha Notes");
        var partialScore = Score(partial, "Alpha Notes");

        Assert.True(exactScore > partialScore);
    }

    [Fact]
    public void Score_AcronymMatch_BeatsUnrelatedTitle()
    {
        var acronymMatch = CreateResult("vscode", "Visual Studio Code", acronym: "vsc");
        var unrelated = CreateResult("video", "Video Player", acronym: "vp");

        var acronymScore = Score(acronymMatch, "vsc");
        var unrelatedScore = Score(unrelated, "vsc");

        Assert.True(acronymScore > unrelatedScore);
    }

    [Fact]
    public void Score_UsageCountBoostsHigherUsedItem()
    {
        var plain = CreateResult("plain", "Notes", normalizedTitle: "notes", usageCount: 0);
        var favored = CreateResult("favored", "Notes", normalizedTitle: "notes", usageCount: 4);

        var plainScore = Score(plain, "notes");
        var favoredScore = Score(favored, "notes");

        Assert.True(favoredScore > plainScore);
    }

    [Fact]
    public void Score_FtsSpecialCharacterWithoutLiteralMatch_ReturnsZero()
    {
        var result = CreateResult("notes", "Release Notes", normalizedTitle: "release notes");

        var score = Score(result, "C++");

        Assert.Equal(0, score);
    }

    [Theory]
    [InlineData("dfrgui", true)]
    [InlineData("programs", false)]
    public void Score_App_IsFoundByItsFileNameButNotItsFolder(string query, bool isFound)
    {
        var app = new SearchResult
        {
            Title = "Defragment and Optimize Drives",
            Path = @"C:\Start Menu\Programs\dfrgui.lnk",
            TypeHint = TypeHints.App
        };

        Assert.Equal(isFound, SearchRanker.Score(app, query, query, [query]) > 0);
    }

    [Fact]
    public void Score_OftenUsedItemThatDoesNotMatch_ReturnsZero()
    {
        var result = CreateResult("notes", "Release Notes", usageCount: 50);

        Assert.Equal(0, Score(result, "xyz"));
    }

    private static int Score(SearchResult result, string query)
    {
        var normalizedQuery = SearchText.Normalize(query);
        var queryTokens = SearchText.Tokenize(normalizedQuery);
        return SearchRanker.Score(result, query, normalizedQuery, queryTokens);
    }

    private static SearchResult CreateResult(
        string id,
        string title,
        string normalizedTitle = "",
        string acronym = "",
        int usageCount = 0)
    {
        return new SearchResult
        {
            Id = id,
            Title = title,
            Path = $@"C:\Test\{title}",
            TypeHint = "File",
            NormalizedTitle = normalizedTitle,
            NormalizedPath = SearchText.Normalize($@"C:\Test\{title}"),
            Acronym = acronym,
            UsageCount = usageCount
        };
    }
}
