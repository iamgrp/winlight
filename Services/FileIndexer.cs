using System;
using System.IO;
using System.Collections.Generic;
using Winlight.Models;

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
        
        var foldersToScan = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
        };
        
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = Path.Combine(userProfile, "Downloads");
        if (Directory.Exists(downloads))
        {
            var list = new List<string>(foldersToScan) { downloads };
            foldersToScan = list.ToArray();
        }

        foreach (var folder in foldersToScan)
        {
            if (Directory.Exists(folder))
            {
                ScanDirectory(folder, results);
            }
        }

        return results;
    }

    private void ScanDirectory(string dir, List<SearchResult> results)
    {
        try
        {
            var dirInfo = new DirectoryInfo(dir);
            if (dirInfo.Attributes.HasFlag(FileAttributes.Hidden) || dirInfo.Attributes.HasFlag(FileAttributes.System))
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

            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var ext = Path.GetExtension(file);
                var typeHint = "File";
                
                if (ImageExtensions.Contains(ext)) typeHint = "Image";
                else if (VideoExtensions.Contains(ext)) typeHint = "Video";
                else if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) continue; // Handled by AppIndexer if needed

                results.Add(new SearchResult
                {
                    Id = file,
                    Title = Path.GetFileName(file),
                    Subtitle = dir,
                    Path = file,
                    TypeHint = typeHint
                });
            }

            foreach (var subDir in Directory.EnumerateDirectories(dir))
            {
                ScanDirectory(subDir, results);
            }
        }
        catch (UnauthorizedAccessException)
        {
            // Ignore
        }
        catch (Exception)
        {
            // Ignore other access errors
        }
    }
}
