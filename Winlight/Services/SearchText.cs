using System.Buffers;
using System.Text;

namespace Winlight.Services;

public static class SearchText
{
    private static readonly SearchValues<char> LikeWildcardCharacters = SearchValues.Create(@"\%_");

    public static string BuildFtsPrefixQuery(string query)
    {
        var querySpan = query.AsSpan().Trim();
        if (querySpan.IsEmpty)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(querySpan.Length + 8);
        foreach (var token in querySpan.Split(' '))
        {
            var term = querySpan[token].Trim();
            if (term.IsEmpty)
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append(" AND ");
            }

            builder.Append('"');
            AppendEscapedFtsTerm(builder, term);
            builder.Append("\"*");
        }

        return builder.ToString();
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
    {
        var normalized = Normalize(value);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        Span<char> stackBuffer = stackalloc char[Math.Min(normalized.Length, 128)];
        char[]? rented = null;
        var buffer = normalized.Length <= stackBuffer.Length
            ? stackBuffer
            : (rented = ArrayPool<char>.Shared.Rent(normalized.Length)).AsSpan(0, normalized.Length);

        try
        {
            var written = 0;
            var nextIsInitial = true;
            foreach (var character in normalized.AsSpan())
            {
                if (character == ' ')
                {
                    nextIsInitial = true;
                    continue;
                }

                if (!nextIsInitial)
                {
                    continue;
                }

                buffer[written++] = character;
                nextIsInitial = false;
            }

            return buffer[..written].ToString();
        }
        finally
        {
            if (rented != null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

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

        Span<char> stackBuffer = stackalloc char[Math.Min(value.Length, 256)];
        char[]? rented = null;
        var buffer = value.Length <= stackBuffer.Length
            ? stackBuffer
            : (rented = ArrayPool<char>.Shared.Rent(value.Length)).AsSpan(0, value.Length);

        try
        {
            var written = 0;
            foreach (var character in value.AsSpan())
            {
                if (character != ' ')
                {
                    buffer[written++] = character;
                }
            }

            return buffer[..written].ToString();
        }
        finally
        {
            if (rented != null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    private static void AppendEscapedFtsTerm(StringBuilder builder, ReadOnlySpan<char> term)
    {
        foreach (var character in term)
        {
            builder.Append(character);
            if (character == '"')
            {
                builder.Append('"');
            }
        }
    }
}
