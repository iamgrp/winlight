using System.Collections.Frozen;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public static class IndexedItemFactory
{
    private static readonly FrozenDictionary<string, string> ExtensionTypeHints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "Image", [".jpeg"] = "Image", [".png"] = "Image", [".gif"] = "Image",
        [".bmp"] = "Image", [".webp"] = "Image", [".tif"] = "Image", [".tiff"] = "Image",
        [".heic"] = "Image", [".heif"] = "Image", [".svg"] = "Image", [".ico"] = "Image",
        [".mp4"] = "Video", [".mkv"] = "Video", [".avi"] = "Video", [".mov"] = "Video",
        [".wmv"] = "Video", [".webm"] = "Video", [".m4v"] = "Video", [".mpeg"] = "Video",
        [".mpg"] = "Video", [".3gp"] = "Video",
        [".mp3"] = "Audio", [".wav"] = "Audio", [".flac"] = "Audio", [".m4a"] = "Audio",
        [".aac"] = "Audio", [".ogg"] = "Audio", [".wma"] = "Audio", [".opus"] = "Audio",
        [".aiff"] = "Audio", [".mid"] = "Audio", [".midi"] = "Audio",
        [".pdf"] = "Document", [".txt"] = "Document", [".rtf"] = "Document", [".md"] = "Document",
        [".doc"] = "Document", [".docx"] = "Document", [".xls"] = "Document", [".xlsx"] = "Document",
        [".ppt"] = "Document", [".pptx"] = "Document", [".csv"] = "Document", [".tsv"] = "Document",
        [".odt"] = "Document", [".ods"] = "Document", [".odp"] = "Document", [".epub"] = "Document",
        [".pages"] = "Document", [".numbers"] = "Document", [".key"] = "Document",
        [".zip"] = "Archive", [".rar"] = "Archive", [".7z"] = "Archive", [".tar"] = "Archive",
        [".gz"] = "Archive", [".bz2"] = "Archive", [".xz"] = "Archive", [".tgz"] = "Archive",
        [".iso"] = "Archive", [".cab"] = "Archive",
        [".exe"] = "Executable", [".msi"] = "Executable", [".msix"] = "Executable",
        [".appx"] = "Executable", [".bat"] = "Executable", [".cmd"] = "Executable",
        [".ps1"] = "Executable", [".com"] = "Executable",
        [".cs"] = "Code", [".csproj"] = "Code", [".sln"] = "Code", [".xaml"] = "Code",
        [".json"] = "Code", [".xml"] = "Code", [".yaml"] = "Code", [".yml"] = "Code",
        [".html"] = "Code", [".css"] = "Code", [".js"] = "Code", [".jsx"] = "Code",
        [".ts"] = "Code", [".tsx"] = "Code", [".py"] = "Code", [".go"] = "Code",
        [".rs"] = "Code", [".java"] = "Code", [".kt"] = "Code", [".kts"] = "Code",
        [".cpp"] = "Code", [".c"] = "Code", [".h"] = "Code", [".hpp"] = "Code",
        [".php"] = "Code", [".rb"] = "Code", [".swift"] = "Code", [".sh"] = "Code",
        [".sql"] = "Code", [".toml"] = "Code", [".ini"] = "Code", [".props"] = "Code",
        [".targets"] = "Code", [".editorconfig"] = "Code"
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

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

    public static SearchResult? CreateAppShortcut(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            return new SearchResult
            {
                Id = path,
                Title = Path.GetFileNameWithoutExtension(path),
                Subtitle = "App",
                Path = path,
                TypeHint = "App",
                Extension = Path.GetExtension(path),
                ParentPath = Path.GetDirectoryName(path) ?? string.Empty,
                LastModified = GetLastModified(path)
            };
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to create app shortcut item for {Path}", path);
            return null;
        }
    }

    private static string GetTypeHint(string extension)
        => ExtensionTypeHints.GetValueOrDefault(extension, "File");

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
