using System;
using System.Linq;
using System.Text;

namespace Winlight.Services;

public static class SearchText
{
    public static string BuildFtsPrefixQuery(string query)
    {
        var terms = Tokenize(query)
            .Select(term => term.Replace("\"", "\"\"", StringComparison.Ordinal))
            .Where(term => term.Length > 0)
            .Select(term => $"\"{term}\"*");

        return string.Join(" AND ", terms);
    }

    public static string EscapeLike(string value)
    {
        return value
            .Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);
    }

    public static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        var previousWasSpace = true;
        foreach (var character in value.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                previousWasSpace = false;
            }
            else if (!previousWasSpace)
            {
                builder.Append(' ');
                previousWasSpace = true;
            }
        }

        return builder.ToString().Trim();
    }

    public static string BuildAcronym(string value)
    {
        return string.Concat(Tokenize(Normalize(value)).Select(token => token[0]));
    }

    public static string[] Tokenize(string normalizedValue)
    {
        return normalizedValue
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static bool IsSimpleFtsQuery(string query)
    {
        return query.All(character => char.IsLetterOrDigit(character) || char.IsWhiteSpace(character));
    }
}
