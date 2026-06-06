using Winlight.Models;

namespace Winlight.Services;

internal static class IndexItemStorageMapper
{
    public static SearchResult PrepareForStorage(SearchResult result, string? scanId)
    {
        var normalizedTitle = SearchText.Normalize(result.Title);
        var normalizedPath = SearchText.Normalize(result.Path);
        return new SearchResult
        {
            Id = result.Id,
            Title = result.Title,
            Subtitle = result.Subtitle,
            Path = result.Path,
            TypeHint = result.TypeHint,
            Extension = result.Extension,
            ParentPath = result.ParentPath,
            NormalizedTitle = normalizedTitle,
            NormalizedPath = normalizedPath,
            Acronym = SearchText.BuildAcronym(result.Title),
            LastModified = result.LastModified,
            LastLaunched = result.LastLaunched,
            UsageCount = result.UsageCount,
            LastSeenScanId = scanId
        };
    }
}
