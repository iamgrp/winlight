using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;
using Winlight.Models;
using Winlight.Services;

namespace Winlight;

/// <summary>
/// Loads result icons in the background and keeps them for the next search. Use it from the UI thread only.
/// </summary>
internal sealed class ResultIconCache
{
    private const int Capacity = 500;

    private readonly Dictionary<string, Task<ImageSource?>> _icons = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Completes with null when Windows has no icon for the item.</summary>
    public Task<ImageSource?> GetAsync(SearchResult result, int size)
    {
        var key = $"{size}|{GetKey(result)}";
        if (_icons.TryGetValue(key, out var icon) && icon is not { IsCompletedSuccessfully: true, Result: null })
        {
            return icon;
        }

        if (_icons.Count >= Capacity)
        {
            _icons.Clear();
        }

        return _icons[key] = LoadAsync(result.Path, size);
    }

    /// <summary>
    /// Apps, programs and folders can have their own icons. Other files share one per type, so a long list needs only a few.
    /// </summary>
    internal static string GetKey(SearchResult result)
        => result.TypeHint switch
        {
            TypeHints.App or TypeHints.Executable or TypeHints.Folder => result.Path,
            _ when result.Extension.Equals(".ico", StringComparison.OrdinalIgnoreCase)
                || result.Extension.Equals(".url", StringComparison.OrdinalIgnoreCase) => result.Path,
            _ => "type:" + result.Extension
        };

    private static async Task<ImageSource?> LoadAsync(string path, int size)
    {
        try
        {
            var icon = await Task.Run(() => ShellIconReader.Read(path, size));
            if (icon == null)
            {
                return null;
            }

            var bitmap = new WriteableBitmap(icon.Width, icon.Height);
            icon.Pixels.CopyTo(bitmap.PixelBuffer);
            bitmap.Invalidate();
            return bitmap;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to load the icon of {Path}", path);
            return null;
        }
    }
}
