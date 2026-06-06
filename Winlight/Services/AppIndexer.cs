using Winlight.Models;

namespace Winlight.Services;

public class AppIndexer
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
            if (!Directory.Exists(dir)) return;

            foreach (var file in Directory.EnumerateFiles(dir, "*.lnk"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                apps.Add(new SearchResult
                {
                    Id = file,
                    Title = name,
                    Subtitle = "App",
                    Path = file,
                    TypeHint = "App",
                    Extension = Path.GetExtension(file),
                    ParentPath = Path.GetDirectoryName(file) ?? string.Empty,
                    LastModified = File.GetLastWriteTimeUtc(file).Ticks
                });
            }

            foreach (var subDir in Directory.EnumerateDirectories(dir))
            {
                ScanDirectory(subDir, apps);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            Serilog.Log.Warning(ex, "Failed to scan app directory: {Dir}", dir);
        }
        catch (Exception ex) { Serilog.Log.Error(ex, "Failed to scan app directory: {Dir}", dir); }
    }
}
