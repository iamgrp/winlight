using System;
using System.IO;
using System.Collections.Generic;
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

    private void ScanDirectory(string dir, List<SearchResult> apps)
    {
        if (!Directory.Exists(dir)) return;

        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                // Exclude some common non-app shortcuts like "Uninstall", "Help" if desired, 
                // but for v1 just index everything in the programs folder.
                apps.Add(new SearchResult
                {
                    Id = file,
                    Title = name,
                    Subtitle = "App",
                    Path = file,
                    TypeHint = "App"
                });
            }
        }
        catch (UnauthorizedAccessException)
        {
            // Ignore folders we can't read
        }
    }
}
