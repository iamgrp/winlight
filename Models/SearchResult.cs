namespace Winlight.Models;

public class SearchResult
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string TypeHint { get; set; } = string.Empty;
    public int Score { get; set; }
}
