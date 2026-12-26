using Winlight.Models;

namespace Winlight.Services;

internal static class SearchRanker
{
    public static int Score(SearchResult result, string rawQuery, string normalizedQuery, string[] queryTokens)
        => Score(result, rawQuery, normalizedQuery, queryTokens, out _);

    /// <param name="isDirectMatch">False when only scattered letters of the query matched.</param>
    public static int Score(SearchResult result, string rawQuery, string normalizedQuery, string[] queryTokens, out bool isDirectMatch)
    {
        isDirectMatch = false;
        var normalizedTitle = string.IsNullOrEmpty(result.NormalizedTitle) ? SearchText.Normalize(result.Title) : result.NormalizedTitle;
        var normalizedPath = string.IsNullOrEmpty(result.NormalizedPath) ? SearchText.Normalize(result.Path) : result.NormalizedPath;
        var acronym = string.IsNullOrEmpty(result.Acronym) ? SearchText.BuildAcronym(result.Title) : result.Acronym;
        var trimmedRawQuery = rawQuery.Trim();

        if (SearchText.ContainsFtsSpecialCharacter(trimmedRawQuery)
            && !result.Title.Contains(trimmedRawQuery, StringComparison.OrdinalIgnoreCase)
            && !result.Path.Contains(trimmedRawQuery, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var score = 0;

        if (string.Equals(result.Title, trimmedRawQuery, StringComparison.OrdinalIgnoreCase))
        {
            score += 1200;
        }

        if (normalizedQuery.Length == 0)
        {
            // The query is punctuation only, and the literal check above already found it.
            score += 100;
            isDirectMatch = true;
            return score;
        }

        if (normalizedTitle == normalizedQuery)
        {
            score += 1000;
        }

        if (normalizedTitle.StartsWith(normalizedQuery, StringComparison.Ordinal))
        {
            score += 700;
        }

        if (acronym.StartsWith(SearchText.RemoveSpaces(normalizedQuery), StringComparison.Ordinal))
        {
            score += 520;
        }

        if (AllTokensMatchPrefix(normalizedTitle, queryTokens))
        {
            score += 420;
        }
        else if (AllTokensContained(normalizedTitle, queryTokens))
        {
            score += 260;
        }

        if (normalizedTitle.Contains(normalizedQuery, StringComparison.Ordinal))
        {
            score += 230;
        }

        if (result.TypeHint == TypeHints.App)
        {
            // The folder says nothing about an app, but people may know its file name, such as "dfrgui".
            if (Path.IsPathFullyQualified(result.Path)
                && AllTokensMatchPrefix(SearchText.Normalize(Path.GetFileNameWithoutExtension(result.Path)), queryTokens))
            {
                score += 250;
            }
        }
        else
        {
            if (normalizedPath.Contains(normalizedQuery, StringComparison.Ordinal))
            {
                score += 80;
            }
            else if (AllTokensContained(normalizedPath, queryTokens))
            {
                score += 50;
            }
        }

        isDirectMatch = score > 0;

        var compactQueryLength = CountNonSpaceCharacters(normalizedQuery);
        if (compactQueryLength >= 3 && IsSubsequenceIgnoringSpaces(normalizedQuery, normalizedTitle))
        {
            score += Math.Min(180, 60 + compactQueryLength * 12);
        }

        // Recency and usage order matches; on their own they do not make an item match.
        if (score == 0)
        {
            return 0;
        }

        if (normalizedQuery.Length <= 2 && result.TypeHint == TypeHints.App)
        {
            score += 120;
        }

        var recentCutoff = DateTime.UtcNow.AddDays(-30).Ticks;
        if (result.LastModified >= recentCutoff)
        {
            score += 30;
        }

        var launchedCutoff = DateTimeOffset.UtcNow.AddDays(-90).ToUnixTimeSeconds();
        if (result.LastLaunched >= launchedCutoff)
        {
            score += 60;
        }

        score += Math.Min(300, result.UsageCount * 25);
        return score;
    }

    private static bool AllTokensMatchPrefix(string normalizedTitle, string[] queryTokens)
    {
        if (queryTokens.Length == 0)
        {
            return false;
        }

        var titleTokens = SearchText.Tokenize(normalizedTitle);
        return queryTokens.All(queryToken => titleTokens.Any(titleToken => titleToken.StartsWith(queryToken, StringComparison.Ordinal)));
    }

    private static bool AllTokensContained(string normalizedTitle, string[] queryTokens)
    {
        return queryTokens.Length > 0 && queryTokens.All(queryToken => normalizedTitle.Contains(queryToken, StringComparison.Ordinal));
    }

    private static int CountNonSpaceCharacters(ReadOnlySpan<char> value)
    {
        var count = 0;
        foreach (var character in value)
        {
            if (character != ' ')
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsSubsequenceIgnoringSpaces(ReadOnlySpan<char> query, ReadOnlySpan<char> value)
    {
        var queryIndex = 0;
        foreach (var character in value)
        {
            while (queryIndex < query.Length && query[queryIndex] == ' ')
            {
                queryIndex++;
            }

            if (queryIndex < query.Length && character != ' ' && character == query[queryIndex])
            {
                queryIndex++;
            }
        }

        return queryIndex == query.Length;
    }
}
