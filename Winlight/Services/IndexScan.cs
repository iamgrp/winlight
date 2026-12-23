namespace Winlight.Services;

/// <summary>
/// Remembers which items one scan has seen, so unchanged rows never have to be rewritten just to mark them as current.
/// Only a 64-bit hash is kept per item; a collision would merely leave one stale row until the next scan.
/// </summary>
public sealed class IndexScan
{
    private readonly HashSet<ulong> _seen = [];

    public void MarkSeen(string id) => _seen.Add(Hash(id));

    public bool HasSeen(string id) => _seen.Contains(Hash(id));

    private static ulong Hash(string value)
    {
        // FNV-1a
        var hash = 14695981039346656037UL;
        foreach (var character in value)
        {
            hash = (hash ^ character) * 1099511628211UL;
        }

        return hash;
    }
}
