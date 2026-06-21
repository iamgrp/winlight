namespace Winlight.Models;

public sealed class SearchResult
{
    public string Id { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Subtitle { get; init; } = string.Empty;

    public string Path { get; init; } = string.Empty;

    public string TypeHint { get; init; } = string.Empty;

    public string Extension { get; init; } = string.Empty;

    public string ParentPath { get; init; } = string.Empty;

    public string NormalizedTitle { get; init; } = string.Empty;

    public string NormalizedPath { get; init; } = string.Empty;

    public string Acronym { get; init; } = string.Empty;

    public long LastModified { get; init; }

    public string? LastSeenScanId { get; init; }

    public long LastLaunched { get; init; }

    public int UsageCount { get; init; }

    public int Score { get; set; }
}
