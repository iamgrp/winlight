namespace Winlight;

/// <summary>
/// Sizes the launcher for a display. <see cref="Scale"/> applies to effective pixels; the other sizes are physical pixels.
/// </summary>
internal readonly record struct LauncherLayout(double Scale, int Width, int CollapsedHeight, int ExpandedHeight, int Top)
{
    private const double DesignWidth = 1024;
    private const double DesignCollapsedHeight = 64 + 48;
    private const double DesignExpandedHeight = 600;
    private const double MaxWidthShare = 0.6;
    private const double MaxHeightShare = 0.66;

    public static LauncherLayout Calculate(int workAreaWidth, int workAreaHeight, double dpiScale)
    {
        var preferred = Math.Clamp(workAreaWidth / 1920.0 * 0.75, 0.4, 2.0);

        // Windows multiplies by the display scaling as well, so cap the result to keep the window on the screen.
        var widest = workAreaWidth * MaxWidthShare / (DesignWidth * dpiScale);
        var tallest = workAreaHeight * MaxHeightShare / (DesignExpandedHeight * dpiScale);
        var scale = Math.Min(preferred, Math.Min(widest, tallest));

        int ToPixels(double designSize) => (int)Math.Round(designSize * scale * dpiScale);
        var collapsedHeight = ToPixels(DesignCollapsedHeight);
        var expandedHeight = ToPixels(DesignExpandedHeight);
        var top = Math.Min((workAreaHeight - collapsedHeight) / 3, workAreaHeight - expandedHeight);
        return new LauncherLayout(scale, ToPixels(DesignWidth), collapsedHeight, expandedHeight, top);
    }
}
