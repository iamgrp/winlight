using Winlight.Models;
using Serilog;

namespace Winlight.Services;

public sealed class AppIndexer
{
    public IEnumerable<SearchResult> GetApps()
    {
        var apps = new List<SearchResult>();

        var userStartMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs");
        var systemStartMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs");

        ScanDirectory(userStartMenu, apps);
        ScanDirectory(systemStartMenu, apps);

        return apps;
    }

    private static void ScanDirectory(string dir, List<SearchResult> apps)
    {
        try
        {
            if (!Directory.Exists(dir))
            {
                return;
            }

            foreach (var file in SafeEnumerate(dir, path => Directory.EnumerateFiles(path, "*.lnk"), "app shortcuts"))
            {
                var app = IndexedItemFactory.CreateAppShortcut(file);
                if (app != null)
                {
                    apps.Add(app);
                }
            }

            foreach (var subDir in SafeEnumerate(dir, Directory.EnumerateDirectories, "app subdirectories"))
            {
                ScanDirectory(subDir, apps);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.Warning(ex, "Failed to scan app directory: {Dir}", dir);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to scan app directory: {Dir}", dir);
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
        catch (UnauthorizedAccessException ex)
        {
            Log.Warning(ex, "Failed to enumerate {Description} in {Dir}", description, directory);
            return [];
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to enumerate {Description} in {Dir}", description, directory);
            return [];
        }
    }
}
