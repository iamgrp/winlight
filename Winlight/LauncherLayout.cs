namespace Winlight;

/// <summary>
/// Sizes the launcher for a display. Everything is in physical pixels except <see cref="RowHeight"/> and
/// <see cref="SearchRowHeight"/>, which are effective pixels for XAML.
/// </summary>
internal readonly record struct LauncherLayout(
    int Width,
    int Top,
    int DialogHeight,
    int MaxVisibleRows,
    double SearchRowHeight,
    double RowHeight,
    double DpiScale)
{
    /// <summary>The space above and below the rows, plus the line that separates them from the search box.</summary>
    public const double ResultsChrome = 17;

    private const double PreferredWidth = 680;
    private const double PreferredDialogHeight = 440;
    private const double BaseSearchRowHeight = 60;
    private const double BaseRowHeight = 52;
    private const double MaxHeightShare = 0.7;
    private const int MostRows = 7;

    /// <param name="textScale">The text size chosen in the Windows accessibility settings, from 1 to 2.25.</param>
    public static LauncherLayout Calculate(int workAreaWidth, int workAreaHeight, double dpiScale, double textScale = 1)
    {
        var availableWidth = workAreaWidth / dpiScale;
        var availableHeight = workAreaHeight / dpiScale;
        var searchRowHeight = BaseSearchRowHeight * textScale;
        var rowHeight = BaseRowHeight * textScale;

        var rows = (int)((availableHeight * MaxHeightShare - searchRowHeight - ResultsChrome) / rowHeight);
        var layout = new LauncherLayout(
            Width: (int)Math.Round(Math.Min(PreferredWidth * Math.Sqrt(textScale), availableWidth * 0.9) * dpiScale),
            Top: 0,
            DialogHeight: (int)Math.Round(Math.Min(PreferredDialogHeight * textScale, availableHeight * 0.9) * dpiScale),
            MaxVisibleRows: Math.Clamp(rows, 1, MostRows),
            SearchRowHeight: searchRowHeight,
            RowHeight: rowHeight,
            DpiScale: dpiScale);

        // Fixed for the display rather than for the number of results, so the search box stays put while typing.
        var tallest = Math.Max(layout.GetHeight(MostRows), layout.DialogHeight);
        return layout with { Top = Math.Max(0, Math.Min(workAreaHeight / 5, workAreaHeight - tallest)) };
    }

    /// <summary>The window height that fits this many rows, up to the most the display has room for.</summary>
    public int GetHeight(int rows)
    {
        var visibleRows = Math.Min(rows, MaxVisibleRows);
        var height = SearchRowHeight + (visibleRows > 0 ? visibleRows * RowHeight + ResultsChrome : 0);
        return (int)Math.Round(height * DpiScale);
    }
}
