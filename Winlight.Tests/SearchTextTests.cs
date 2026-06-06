using Winlight.Services;
using Xunit;

namespace Winlight.Tests;

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("  Alpha   Beta  ", "alpha beta")]
    [InlineData("C++ Guide.pdf", "c guide pdf")]
    [InlineData("Résumé_2026", "résumé 2026")]
    public void Normalize_InputText_ReturnsLowercaseSearchText(string value, string expected)
    {
        var normalized = SearchText.Normalize(value);

        Assert.Equal(expected, normalized);
    }

    [Fact]
    public void BuildFtsPrefixQuery_MultipleTerms_QuotesAndPrefixesTerms()
    {
        var query = SearchText.BuildFtsPrefixQuery("alpha beta");

        Assert.Equal("\"alpha\"* AND \"beta\"*", query);
    }

    [Fact]
    public void EscapeLike_WildcardsAndEscapeCharacter_TreatsCharactersAsLiterals()
    {
        var escaped = SearchText.EscapeLike(@"100%\_done");

        Assert.Equal(@"100\%\\\_done", escaped);
    }

    [Theory]
    [InlineData("Visual Studio Code", "vsc")]
    [InlineData("  alpha-beta  gamma", "abg")]
    public void BuildAcronym_Words_ReturnsInitials(string value, string expected)
    {
        var acronym = SearchText.BuildAcronym(value);

        Assert.Equal(expected, acronym);
    }

    [Theory]
    [InlineData("alpha beta", true)]
    [InlineData("c++", false)]
    [InlineData("report_2026", false)]
    public void IsSimpleFtsQuery_QueryText_ReturnsWhetherFtsCanParseIt(string query, bool expected)
    {
        Assert.Equal(expected, SearchText.IsSimpleFtsQuery(query));
    }
}
