using System;
using System.IO;
using System.Collections.Generic;
using Winlight.Models;
using Serilog;

namespace Winlight.Services;

public class FileIndexer
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) 
    { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp" };
    
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) 
    { ".mp4", ".mkv", ".avi", ".mov", ".wmv" };

    public IEnumerable<SearchResult> GetFilesAndFolders()
    {
        var results = new List<SearchResult>();
        
        var foldersToScan = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.IsReady && drive.DriveType == DriveType.Fixed)
            {
                var root = drive.RootDirectory.FullName;
                if (!root.StartsWith("C:", StringComparison.OrdinalIgnoreCase))
                {
                    foldersToScan.Add(root);
                }
            }
        }
        
        // Diagnostic log
        var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "WinlightIndexerLog.txt");
        File.WriteAllLines(logPath, foldersToScan);

        foreach (var folder in foldersToScan)
        {
            if (Directory.Exists(folder))
            {
                ScanDirectory(folder, results, true);
            }
        }

        // Explicitly add AppData folders so they are searchable, without recursively indexing all their cache/temp files
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var appDataRoot = Path.GetDirectoryName(localAppData);

        if (!string.IsNullOrEmpty(appDataRoot) && Directory.Exists(appDataRoot))
        {
            results.Add(new SearchResult
            {
                Id = appDataRoot,
                Title = "AppData",
                Subtitle = appDataRoot,
                Path = appDataRoot,
                TypeHint = "Folder"
            });
        }

        if (!string.IsNullOrEmpty(roamingAppData) && Directory.Exists(roamingAppData))
        {
            results.Add(new SearchResult
            {
                Id = roamingAppData,
                Title = "Roaming",
                Subtitle = roamingAppData,
                Path = roamingAppData,
                TypeHint = "Folder"
            });
        }

        if (!string.IsNullOrEmpty(localAppData) && Directory.Exists(localAppData))
        {
            results.Add(new SearchResult
            {
                Id = localAppData,
                Title = "Local",
                Subtitle = localAppData,
                Path = localAppData,
                TypeHint = "Folder"
            });
        }

        return results;
    }

    private void ScanDirectory(string dir, List<SearchResult> results, bool isRoot = false)
    {
        try
        {
            var dirInfo = new DirectoryInfo(dir);
            if (!isRoot && (dirInfo.Attributes.HasFlag(FileAttributes.Hidden) || dirInfo.Attributes.HasFlag(FileAttributes.System)))
            {
                return;
            }

            results.Add(new SearchResult
            {
                Id = dir,
                Title = Path.GetFileName(dir),
                Subtitle = Path.GetDirectoryName(dir) ?? "",
                Path = dir,
                TypeHint = "Folder"
            });
        }
        catch (UnauthorizedAccessException) { return; }
        catch (Exception ex) { Log.Warning(ex, "Failed to read directory info for {Dir}", dir); return; }

        try
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var ext = Path.GetExtension(file);
                var typeHint = "File";
                
                if (ImageExtensions.Contains(ext)) typeHint = "Image";
                else if (VideoExtensions.Contains(ext)) typeHint = "Video";
                else if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) continue;

                results.Add(new SearchResult
                {
                    Id = file,
                    Title = Path.GetFileName(file),
                    Subtitle = dir,
                    Path = file,
                    TypeHint = typeHint
                });
            }
        }
        catch (UnauthorizedAccessException) { /* Ignore unreadable files */ }
        catch (Exception ex) { Log.Warning(ex, "Failed to enumerate files in {Dir}", dir); }

        try
        {
            foreach (var subDir in Directory.EnumerateDirectories(dir))
            {
                ScanDirectory(subDir, results, false);
            }
        }
        catch (UnauthorizedAccessException) { /* Ignore unreadable subdirectories */ }
        catch (Exception ex) { Log.Warning(ex, "Failed to enumerate subdirectories in {Dir}", dir); }
    }
}
