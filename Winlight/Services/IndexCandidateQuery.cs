namespace Winlight.Services;

internal sealed class IndexCandidateQuery
{
    private IndexCandidateQuery()
    {
    }

    public required string WhereClause { get; init; }

    public required string NormalizedQuery { get; init; }

    public required string PrefixQuery { get; init; }

    public required string ContainsQuery { get; init; }

    public required string FirstCharacterQuery { get; init; }

    public required string RawContainsQuery { get; init; }

    public required string FtsQuery { get; init; }

    public required int CandidateLimit { get; init; }

    public static IndexCandidateQuery Create(string query, int candidateLimit)
    {
        var normalizedQuery = SearchText.Normalize(query);
        var escapedNormalized = SearchText.EscapeLike(normalizedQuery);
        var escapedRaw = SearchText.EscapeLike(query.Trim());
        var ftsQuery = SearchText.BuildFtsPrefixQuery(normalizedQuery);
        var clauses = new List<string>
        {
            "i.NormalizedTitle = @NormalizedQuery",
            "i.NormalizedTitle LIKE @PrefixQuery ESCAPE '\\'",
            "i.Acronym LIKE @PrefixQuery ESCAPE '\\'"
        };

        if (SearchText.IsSimpleFtsQuery(normalizedQuery) && !string.IsNullOrWhiteSpace(ftsQuery))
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
            WhereClause = string.Join(" OR ", clauses),
            NormalizedQuery = normalizedQuery,
            PrefixQuery = escapedNormalized + "%",
            ContainsQuery = "%" + escapedNormalized + "%",
            FirstCharacterQuery = normalizedQuery.Length == 0 ? "%" : SearchText.EscapeLike(normalizedQuery[..1]) + "%",
            RawContainsQuery = "%" + escapedRaw + "%",
            FtsQuery = ftsQuery,
            CandidateLimit = candidateLimit
        };
    }
}
