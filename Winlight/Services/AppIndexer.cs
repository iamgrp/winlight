using Serilog;
using Winlight.Models;

namespace Winlight.Services;

/// <param name="IsComplete">False when some apps could not be listed, so missing ones must not be treated as uninstalled.</param>
public sealed record AppScanResult(IReadOnlyList<SearchResult> Apps, bool IsComplete);

public sealed class AppIndexer(IStoreAppCatalog? storeAppCatalog = null, IReadOnlyList<string>? shortcutFolders = null)
{
    private readonly IStoreAppCatalog _storeAppCatalog = storeAppCatalog ?? new ShellStoreAppCatalog();

    public IReadOnlyList<string> ShortcutFolders { get; } = shortcutFolders ??
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
    ];

    public AppScanResult GetApps()
    {
        var apps = new List<SearchResult>();
        foreach (var folder in ShortcutFolders)
        {
            ScanDirectory(folder, apps);
        }

        var storeApps = _storeAppCatalog.GetApps();
        if (storeApps != null)
        {
            var knownTitles = apps.Select(app => app.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
            apps.AddRange(storeApps
                .Where(app => !knownTitles.Contains(app.Name))
                .Select(app => IndexedItemFactory.CreateStoreApp(app.Name, app.AppUserModelId)));
        }

        return new AppScanResult(apps, IsComplete: storeApps != null);
    }

    private static void ScanDirectory(string directory, List<SearchResult> apps)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in SafeEnumerate(directory, path => Directory.EnumerateFiles(path, "*.lnk"), "app shortcuts"))
        {
            var app = IndexedItemFactory.CreateAppShortcut(file);
            if (app != null)
            {
                apps.Add(app);
            }
        }

        foreach (var subdirectory in SafeEnumerate(directory, Directory.EnumerateDirectories, "app subdirectories"))
        {
            ScanDirectory(subdirectory, apps);
        }
    }

    private static IReadOnlyList<string> SafeEnumerate(
        string directory,
        Func<string, IEnumerable<string>> enumerate,
        string description)
    {
        try
        {
            return enumerate(directory).ToArray();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to enumerate {Description} in {Directory}", description, directory);
            return [];
        }
    }
}
