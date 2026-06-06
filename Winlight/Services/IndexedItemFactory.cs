using System;
using System.Collections.Generic;
using System.IO;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public static class IndexedItemFactory
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic", ".heif", ".svg", ".ico"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".m4v", ".mpeg", ".mpg", ".3gp"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma", ".opus", ".aiff", ".mid", ".midi"
    };

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".txt", ".rtf", ".md", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".csv", ".tsv",
        ".odt", ".ods", ".odp", ".epub", ".pages", ".numbers", ".key"
    };

    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".tgz", ".iso", ".cab"
    };

    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msix", ".appx", ".bat", ".cmd", ".ps1", ".com"
    };

    private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csproj", ".sln", ".xaml", ".json", ".xml", ".yaml", ".yml", ".html", ".css", ".js", ".jsx",
        ".ts", ".tsx", ".py", ".go", ".rs", ".java", ".kt", ".kts", ".cpp", ".c", ".h", ".hpp", ".php",
        ".rb", ".swift", ".sh", ".sql", ".toml", ".ini", ".props", ".targets", ".editorconfig"
    };

    public static SearchResult? Create(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                return new SearchResult
                {
                    Id = path,
                    Title = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                    Subtitle = Path.GetDirectoryName(path) ?? string.Empty,
                    Path = path,
                    TypeHint = "Folder",
                    ParentPath = Path.GetDirectoryName(path) ?? string.Empty,
                    LastModified = GetLastModified(path)
                };
            }

            if (!File.Exists(path))
            {
                return null;
            }

            var extension = Path.GetExtension(path);
            if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var typeHint = GetTypeHint(extension);

            return new SearchResult
            {
                Id = path,
                Title = Path.GetFileName(path),
                Subtitle = Path.GetDirectoryName(path) ?? string.Empty,
                Path = path,
                TypeHint = typeHint,
                Extension = extension,
                ParentPath = Path.GetDirectoryName(path) ?? string.Empty,
                LastModified = GetLastModified(path)
            };
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to create indexed item for {Path}", path);
            return null;
        }
    }

    private static string GetTypeHint(string extension)
    {
        if (ImageExtensions.Contains(extension))
        {
            return "Image";
        }

        if (VideoExtensions.Contains(extension))
        {
            return "Video";
        }

        if (AudioExtensions.Contains(extension))
        {
            return "Audio";
        }

        if (DocumentExtensions.Contains(extension))
        {
            return "Document";
        }

        if (ArchiveExtensions.Contains(extension))
        {
            return "Archive";
        }

        if (ExecutableExtensions.Contains(extension))
        {
            return "Executable";
        }

        if (CodeExtensions.Contains(extension))
        {
            return "Code";
        }

        return "File";
    }

    private static long GetLastModified(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path).Ticks;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read last modified timestamp for {Path}", path);
            return 0;
        }
    }
}
