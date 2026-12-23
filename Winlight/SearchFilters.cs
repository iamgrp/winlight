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

    public static string NextAfter(string current) => Move(current, 1);

    public static string PreviousBefore(string current) => Move(current, OrderedFilters.Length - 1);

    public static string GetDisplayName(string filter) => filter switch
    {
        "Apps" => "Apps only",
        "FilesAndFolders" => "Files and folders only",
        "Image" => "Images only",
        "Video" => "Videos only",
        _ => "All results"
    };

    private static string Move(string current, int steps)
        => OrderedFilters[(Array.IndexOf(OrderedFilters, current) + steps) % OrderedFilters.Length];
}
