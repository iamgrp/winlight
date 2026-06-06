using Winlight.Models;

namespace Winlight.Services;

internal static class SearchResultBatchWriter
{
    public static async Task WriteAsync(
        IEnumerable<SearchResult> results,
        int batchSize,
        Func<IReadOnlyList<SearchResult>, CancellationToken, Task> writeBatchAsync,
        CancellationToken cancellationToken = default)
    {
        var batch = new List<SearchResult>(batchSize);
        foreach (var result in results)
        {
            cancellationToken.ThrowIfCancellationRequested();
            batch.Add(result);
            if (batch.Count < batchSize)
            {
                continue;
            }

            await writeBatchAsync(batch, cancellationToken).ConfigureAwait(false);
            batch.Clear();
        }

        if (batch.Count > 0)
        {
            await writeBatchAsync(batch, cancellationToken).ConfigureAwait(false);
        }
    }
}
