namespace Winlight;

internal static class SearchFilters
{
    public const string All = "All";

    public static readonly string[] OrderedFilters =
    [
        All,
        "Apps",
        "FilesAndFolders",
        "Image",
        "Video"
    ];

    public static string NextAfter(string current)
    {
        var index = Array.IndexOf(OrderedFilters, current);
        return OrderedFilters[(index + 1) % OrderedFilters.Length];
    }
}
