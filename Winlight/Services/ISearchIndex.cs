using Winlight.Models;

namespace Winlight.Services;

public interface ISearchIndex
{
    Task<List<SearchResult>> SearchAsync(string query, string filter = "All", CancellationToken cancellationToken = default);

    Task IncrementUsageCountAsync(string id);
}
