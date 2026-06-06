using System.Buffers;
using System.Text;

namespace Winlight.Services;

public static class SearchText
{
    private static readonly SearchValues<char> LikeWildcardCharacters = SearchValues.Create(@"\%_");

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
        if (value.AsSpan().IndexOfAny(LikeWildcardCharacters) < 0)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 4);
        foreach (var character in value)
        {
            if (character is '\\' or '%' or '_')
            {
                builder.Append('\\');
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    public static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        if (value.Length <= 256)
        {
            Span<char> buffer = stackalloc char[value.Length];
            return NormalizeInto(value.AsSpan(), buffer);
        }

        var rented = ArrayPool<char>.Shared.Rent(value.Length);
        try
        {
            return NormalizeInto(value.AsSpan(), rented.AsSpan(0, value.Length));
        }
        finally
        {
            ArrayPool<char>.Shared.Return(rented);
        }
    }

    private static string NormalizeInto(ReadOnlySpan<char> value, Span<char> buffer)
    {
        var written = 0;
        var previousWasSpace = true;
        foreach (var character in value)
        {
            var lower = char.ToLowerInvariant(character);
            if (char.IsLetterOrDigit(lower))
            {
                buffer[written++] = lower;
                previousWasSpace = false;
            }
            else if (!previousWasSpace)
            {
                buffer[written++] = ' ';
                previousWasSpace = true;
            }
        }

        if (written > 0 && buffer[written - 1] == ' ')
        {
            written--;
        }

        return buffer[..written].ToString();
    }

    public static string BuildAcronym(string value)
        => string.Concat(Tokenize(Normalize(value)).Select(token => token[0]));

    public static string[] Tokenize(string normalizedValue) =>
        normalizedValue
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool IsSimpleFtsQuery(string query)
        => !ContainsFtsSpecialCharacter(query);

    public static bool ContainsFtsSpecialCharacter(string query)
    {
        foreach (var character in query.AsSpan())
        {
            if (!char.IsLetterOrDigit(character) && !char.IsWhiteSpace(character))
            {
                return true;
            }
        }

        return false;
    }

    public static string RemoveSpaces(string value)
    {
        if (!value.Contains(' ', StringComparison.Ordinal))
        {
            return value;
        }

        return string.Concat(value.Where(character => character != ' '));
    }
}
