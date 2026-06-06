namespace Winlight.Models;

public class IndexedItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string TypeHint { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public string ParentPath { get; set; } = string.Empty;
    public string NormalizedTitle { get; set; } = string.Empty;
    public string NormalizedPath { get; set; } = string.Empty;
    public string Acronym { get; set; } = string.Empty;
    public long LastModified { get; set; }
    public string? LastSeenScanId { get; set; }
}

public class SearchCandidate : IndexedItem
{
    public long LastLaunched { get; set; }
    public int UsageCount { get; set; }
    public int Score { get; set; }
}

public class SearchResult : SearchCandidate
{
}
