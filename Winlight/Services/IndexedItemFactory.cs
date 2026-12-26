using System.Collections.Frozen;
using Serilog;
using Winlight.Models;

namespace Winlight.Services;

public static class IndexedItemFactory
{
    public const string StoreAppPathPrefix = @"shell:AppsFolder\";

    private static readonly FrozenDictionary<string, string> ExtensionTypeHints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = TypeHints.Image, [".jpeg"] = TypeHints.Image, [".png"] = TypeHints.Image, [".gif"] = TypeHints.Image,
        [".bmp"] = TypeHints.Image, [".webp"] = TypeHints.Image, [".tif"] = TypeHints.Image, [".tiff"] = TypeHints.Image,
        [".heic"] = TypeHints.Image, [".heif"] = TypeHints.Image, [".svg"] = TypeHints.Image, [".ico"] = TypeHints.Image,
        [".mp4"] = TypeHints.Video, [".mkv"] = TypeHints.Video, [".avi"] = TypeHints.Video, [".mov"] = TypeHints.Video,
        [".wmv"] = TypeHints.Video, [".webm"] = TypeHints.Video, [".m4v"] = TypeHints.Video, [".mpeg"] = TypeHints.Video,
        [".mpg"] = TypeHints.Video, [".3gp"] = TypeHints.Video,
        [".mp3"] = TypeHints.Audio, [".wav"] = TypeHints.Audio, [".flac"] = TypeHints.Audio, [".m4a"] = TypeHints.Audio,
        [".aac"] = TypeHints.Audio, [".ogg"] = TypeHints.Audio, [".wma"] = TypeHints.Audio, [".opus"] = TypeHints.Audio,
        [".aiff"] = TypeHints.Audio, [".mid"] = TypeHints.Audio, [".midi"] = TypeHints.Audio,
        [".pdf"] = TypeHints.Document, [".txt"] = TypeHints.Document, [".rtf"] = TypeHints.Document, [".md"] = TypeHints.Document,
        [".doc"] = TypeHints.Document, [".docx"] = TypeHints.Document, [".xls"] = TypeHints.Document, [".xlsx"] = TypeHints.Document,
        [".ppt"] = TypeHints.Document, [".pptx"] = TypeHints.Document, [".csv"] = TypeHints.Document, [".tsv"] = TypeHints.Document,
        [".odt"] = TypeHints.Document, [".ods"] = TypeHints.Document, [".odp"] = TypeHints.Document, [".epub"] = TypeHints.Document,
        [".pages"] = TypeHints.Document, [".numbers"] = TypeHints.Document, [".key"] = TypeHints.Document,
        [".zip"] = TypeHints.Archive, [".rar"] = TypeHints.Archive, [".7z"] = TypeHints.Archive, [".tar"] = TypeHints.Archive,
        [".gz"] = TypeHints.Archive, [".bz2"] = TypeHints.Archive, [".xz"] = TypeHints.Archive, [".tgz"] = TypeHints.Archive,
        [".iso"] = TypeHints.Archive, [".cab"] = TypeHints.Archive,
        [".exe"] = TypeHints.Executable, [".msi"] = TypeHints.Executable, [".msix"] = TypeHints.Executable,
        [".appx"] = TypeHints.Executable, [".bat"] = TypeHints.Executable, [".cmd"] = TypeHints.Executable,
        [".ps1"] = TypeHints.Executable, [".com"] = TypeHints.Executable,
        [".cs"] = TypeHints.Code, [".csproj"] = TypeHints.Code, [".sln"] = TypeHints.Code, [".xaml"] = TypeHints.Code,
        [".json"] = TypeHints.Code, [".xml"] = TypeHints.Code, [".yaml"] = TypeHints.Code, [".yml"] = TypeHints.Code,
        [".html"] = TypeHints.Code, [".css"] = TypeHints.Code, [".js"] = TypeHints.Code, [".jsx"] = TypeHints.Code,
        [".ts"] = TypeHints.Code, [".tsx"] = TypeHints.Code, [".py"] = TypeHints.Code, [".go"] = TypeHints.Code,
        [".rs"] = TypeHints.Code, [".java"] = TypeHints.Code, [".kt"] = TypeHints.Code, [".kts"] = TypeHints.Code,
        [".cpp"] = TypeHints.Code, [".c"] = TypeHints.Code, [".h"] = TypeHints.Code, [".hpp"] = TypeHints.Code,
        [".php"] = TypeHints.Code, [".rb"] = TypeHints.Code, [".swift"] = TypeHints.Code, [".sh"] = TypeHints.Code,
        [".sql"] = TypeHints.Code, [".toml"] = TypeHints.Code, [".ini"] = TypeHints.Code, [".props"] = TypeHints.Code,
        [".targets"] = TypeHints.Code, [".editorconfig"] = TypeHints.Code
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static SearchResult? Create(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                var title = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrEmpty(title))
                {
                    title = Path.GetPathRoot(path)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) ?? path;
                }

                return new SearchResult
                {
                    Id = path,
                    Title = title,
                    Subtitle = Path.GetDirectoryName(path) ?? string.Empty,
                    Path = path,
                    TypeHint = TypeHints.Folder,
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

    public static SearchResult? CreateAppShortcut(string path, string subtitle = "")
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
                Title = ShellDisplayName.Read(path) ?? Path.GetFileNameWithoutExtension(path),
                Subtitle = subtitle,
                Path = path,
                TypeHint = TypeHints.App,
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

    /// <summary>
    /// Creates an app that Windows opens by its id. The shell: path works anywhere a file path does when launching.
    /// </summary>
    public static SearchResult CreateStoreApp(string name, string appUserModelId)
    {
        var path = StoreAppPathPrefix + appUserModelId;
        return new SearchResult
        {
            Id = path,
            Title = name,
            Path = path,
            TypeHint = TypeHints.App
        };
    }

    /// <summary>
    /// Creates an app that is opened by its program file. The file itself can be indexed too, so the app needs its own id.
    /// </summary>
    public static SearchResult CreateInstalledProgram(string name, string path)
        => new()
        {
            Id = "app:" + path,
            Title = name,
            Path = path,
            TypeHint = TypeHints.App,
            Extension = Path.GetExtension(path),
            ParentPath = Path.GetDirectoryName(path) ?? string.Empty,
            LastModified = GetLastModified(path)
        };

    private static string GetTypeHint(string extension)
        => ExtensionTypeHints.GetValueOrDefault(extension, TypeHints.File);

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
