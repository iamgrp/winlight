namespace Winlight.Services;

/// <summary>
/// Selects the rows worth ranking. Properties double as SQL parameters.
/// </summary>
internal sealed class IndexCandidateQuery
{
    private IndexCandidateQuery()
    {
    }

    public required string Clauses { get; init; }

    public required string NormalizedQuery { get; init; }

    public string PrefixEnd { get; private init; } = string.Empty;

    public string AcronymQuery { get; private init; } = string.Empty;

    public string AcronymEnd { get; private init; } = string.Empty;

    public string FtsQuery { get; private init; } = string.Empty;

    public string FtsTitleQuery { get; private init; } = string.Empty;

    public string PrefixQuery { get; private init; } = string.Empty;

    public string ContainsQuery { get; private init; } = string.Empty;

    public string FirstCharacterQuery { get; private init; } = string.Empty;

    public string RawContainsQuery { get; private init; } = string.Empty;

    public int CandidateLimit { get; private init; }

    /// <summary>
    /// Takes the best rows from several indexes. Each source has its own limit, so thousands of files whose folder
    /// happens to match cannot crowd out an app, an exact name, or something the user opens often.
    /// </summary>
    public static IndexCandidateQuery CreateIndexed(string normalizedQuery, string filter)
    {
        var filterClause = GetFilterClause(filter);
        var acronym = SearchText.RemoveSpaces(normalizedQuery);
        var fts = SearchText.BuildFtsPrefixQuery(normalizedQuery);
        var sources = new List<string>
        {
            $"SELECT i.ItemKey FROM Items i WHERE i.NormalizedTitle >= @NormalizedQuery AND i.NormalizedTitle < @PrefixEnd {filterClause} ORDER BY i.NormalizedTitle LIMIT 200",
            $"SELECT i.ItemKey FROM Items i WHERE i.Acronym >= @AcronymQuery AND i.Acronym < @AcronymEnd {filterClause} ORDER BY i.Acronym LIMIT 200",
            $"SELECT i.ItemKey FROM Items i WHERE i.UsageCount > 0 {filterClause} ORDER BY i.UsageCount DESC LIMIT 500",
            $"SELECT i.ItemKey FROM ItemsSearch s CROSS JOIN Items i ON i.ItemKey = s.rowid WHERE ItemsSearch MATCH @FtsTitleQuery {filterClause} ORDER BY s.rowid DESC LIMIT 500",
            $"SELECT i.ItemKey FROM ItemsSearch s CROSS JOIN Items i ON i.ItemKey = s.rowid WHERE ItemsSearch MATCH @FtsQuery {filterClause} ORDER BY s.rowid DESC LIMIT 300"
        };

        if (filter is SearchFilters.All or "Apps" or "App")
        {
            // There are only a few hundred apps, so rank all of them.
            sources.Add("SELECT i.ItemKey FROM Items i WHERE i.TypeHint = 'App' LIMIT 5000");
        }

        return new IndexCandidateQuery
        {
            Clauses = $"WHERE i.ItemKey IN ({string.Join(" UNION ", sources.Select(source => $"SELECT ItemKey FROM ({source})"))});",
            NormalizedQuery = normalizedQuery,
            PrefixEnd = normalizedQuery + '\uFFFF',
            AcronymQuery = acronym,
            AcronymEnd = acronym + '\uFFFF',
            FtsQuery = fts,
            FtsTitleQuery = $"Title : ({fts})"
        };
    }

    /// <summary>
    /// Selects what was opened last, already in display order.
    /// </summary>
    public static IndexCandidateQuery CreateRecent(string filter, int limit)
        => new()
        {
            Clauses = $"WHERE i.UsageCount > 0 {GetFilterClause(filter)} ORDER BY i.LastLaunched DESC, i.UsageCount DESC LIMIT @CandidateLimit;",
            NormalizedQuery = string.Empty,
            CandidateLimit = limit
        };

    /// <summary>
    /// Reads the whole table to find text in the middle of words. Only used when the indexes found nothing.
    /// </summary>
    public static IndexCandidateQuery CreateFallback(string query, string filter, int candidateLimit)
    {
        var normalizedQuery = SearchText.Normalize(query);
        var escapedNormalized = SearchText.EscapeLike(normalizedQuery);
        var clauses = new List<string>();

        if (normalizedQuery.Length > 0)
        {
            clauses.Add("i.NormalizedTitle LIKE @PrefixQuery ESCAPE '\\'");
            clauses.Add("i.Acronym LIKE @PrefixQuery ESCAPE '\\'");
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

        if (SearchText.ContainsFtsSpecialCharacter(query))
        {
            clauses.Add("i.Title LIKE @RawContainsQuery ESCAPE '\\'");
            if (query.Length >= 4)
            {
                clauses.Add("i.Path LIKE @RawContainsQuery ESCAPE '\\'");
            }
        }

        return new IndexCandidateQuery
        {
            Clauses = $"""
                WHERE ({(clauses.Count == 0 ? "0" : string.Join(" OR ", clauses))}) {GetFilterClause(filter)}
                ORDER BY
                    CASE
                        WHEN i.NormalizedTitle = @NormalizedQuery THEN 1
                        WHEN i.NormalizedTitle LIKE @PrefixQuery ESCAPE '\' THEN 2
                        WHEN i.Acronym LIKE @PrefixQuery ESCAPE '\' THEN 2
                        WHEN i.NormalizedTitle LIKE @ContainsQuery ESCAPE '\' THEN 3
                        WHEN i.NormalizedPath LIKE @ContainsQuery ESCAPE '\' THEN 4
                        ELSE 5
                    END
                LIMIT @CandidateLimit;
                """,
            NormalizedQuery = normalizedQuery,
            PrefixQuery = escapedNormalized + "%",
            ContainsQuery = "%" + escapedNormalized + "%",
            FirstCharacterQuery = normalizedQuery.Length == 0 ? "%" : SearchText.EscapeLike(normalizedQuery[..1]) + "%",
            RawContainsQuery = "%" + SearchText.EscapeLike(query.Trim()) + "%",
            CandidateLimit = candidateLimit
        };
    }

    private static string GetFilterClause(string filter)
        => filter switch
        {
            "Apps" or "App" => "AND i.TypeHint = 'App'",
            "FilesAndFolders" => "AND i.TypeHint <> 'App'",
            "Image" => "AND i.TypeHint = 'Image'",
            "Video" => "AND i.TypeHint = 'Video'",
            _ => string.Empty
        };
}
