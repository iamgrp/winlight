using Serilog;
using Winlight.Models;

namespace Winlight.Services;

/// <param name="IsComplete">False when some apps could not be listed, so missing ones must not be treated as uninstalled.</param>
/// <param name="DuplicatePaths">Shortcuts left out because another one opens the same program.</param>
public sealed record AppScanResult(IReadOnlyList<SearchResult> Apps, bool IsComplete, IReadOnlySet<string> DuplicatePaths);

public sealed class AppIndexer(
    IStoreAppCatalog? storeAppCatalog = null,
    IReadOnlyList<string>? shortcutFolders = null,
    Func<string, ShortcutTarget?>? readShortcutTarget = null,
    IInstalledProgramCatalog? installedProgramCatalog = null)
{
    private readonly IStoreAppCatalog _storeAppCatalog = storeAppCatalog ?? new ShellStoreAppCatalog();
    private readonly Func<string, ShortcutTarget?> _readShortcutTarget = readShortcutTarget ?? ShortcutTargetReader.Read;
    private readonly IInstalledProgramCatalog _installedProgramCatalog = installedProgramCatalog ?? new RegistryInstalledProgramCatalog();

    public IReadOnlyList<string> ShortcutFolders { get; } = shortcutFolders ??
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
    ];

    public AppScanResult GetApps()
    {
        var shortcuts = new List<string>();
        foreach (var folder in ShortcutFolders)
        {
            FindShortcuts(folder, shortcuts);
        }

        // Both folders can be the same one when a company redirects them.
        shortcuts = shortcuts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var targets = shortcuts.ToDictionary(path => path, path => _readShortcutTarget(path) ?? new ShortcutTarget(path, string.Empty));
        var apps = new List<SearchResult>();
        var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sameName in shortcuts.GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase))
        {
            AddShortcuts(sameName.ToList(), targets, apps, duplicates);
        }

        var knownTitles = apps.Select(app => app.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var storeApps = _storeAppCatalog.GetApps();
        var withoutShortcut = (storeApps ?? []).Where(app => !knownTitles.Contains(app.Name)).ToList();
        apps.AddRange(withoutShortcut.Select(app => IndexedItemFactory.CreateStoreApp(app.Name, app.AppUserModelId)));
        knownTitles.UnionWith(withoutShortcut.Select(app => app.Name));

        // A shortcut with arguments, for example one that opens a project, does not replace the program itself.
        var knownPrograms = targets.Values.Where(target => target.Arguments.Length == 0).Select(target => target.Path)
            .Concat((storeApps ?? []).Select(app => app.TargetPath ?? string.Empty))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var installedPrograms = _installedProgramCatalog.GetPrograms();
        foreach (var program in installedPrograms ?? [])
        {
            if (!knownPrograms.Contains(program.Path) && knownTitles.Add(program.Name))
            {
                apps.Add(IndexedItemFactory.CreateInstalledProgram(program.Name, program.Path));
            }
        }

        return new AppScanResult(apps, IsComplete: storeApps != null && installedPrograms != null, duplicates);
    }

    /// <summary>
    /// Installers often add an app to the Start menu twice, for example directly and in a folder. Keeps one shortcut per
    /// program, and shows the folder when shortcuts with the same name open different things.
    /// </summary>
    private void AddShortcuts(
        IReadOnlyList<string> sameName,
        IReadOnlyDictionary<string, ShortcutTarget> targets,
        List<SearchResult> apps,
        HashSet<string> duplicates)
    {
        var kept = sameName.Count == 1 ? sameName : RemoveDuplicates(sameName, targets);
        duplicates.UnionWith(sameName.Except(kept));
        foreach (var path in kept)
        {
            var subtitle = kept.Count == 1 ? string.Empty : GetFolderName(path);
            if (IndexedItemFactory.CreateAppShortcut(path, subtitle) is { } app)
            {
                apps.Add(app);
            }
        }
    }

    private static List<string> RemoveDuplicates(IReadOnlyList<string> sameName, IReadOnlyDictionary<string, ShortcutTarget> targets)
    {
        // Shortcuts in the Startup folder may open the app hidden, so they only count when there is no other.
        var candidates = sameName.Where(path => !IsInStartupFolder(path)).ToList();
        if (candidates.Count == 0)
        {
            candidates = sameName.ToList();
        }

        return candidates
            .OrderBy(path => path.Count(character => character == Path.DirectorySeparatorChar))
            .Select(path => (Path: path, Target: targets[path]))
            .GroupBy(shortcut => shortcut.Target.Path, StringComparer.OrdinalIgnoreCase)
            .SelectMany(sameProgram =>
            {
                // Different arguments can mean different tools, as with command prompts, unless one just opens the program.
                var plain = sameProgram.Where(shortcut => shortcut.Target.Arguments.Length == 0).Take(1).ToList();
                return plain.Count > 0 ? plain : sameProgram.DistinctBy(shortcut => shortcut.Target.Arguments);
            })
            .Select(shortcut => shortcut.Path)
            .ToList();
    }

    private string GetFolderName(string shortcutPath)
    {
        var folder = Path.GetDirectoryName(shortcutPath) ?? string.Empty;
        return ShortcutFolders.Contains(folder, StringComparer.OrdinalIgnoreCase) ? "Start menu" : Path.GetFileName(folder);
    }

    private static bool IsInStartupFolder(string path)
        => string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "Startup", StringComparison.OrdinalIgnoreCase);

    private static void FindShortcuts(string directory, List<string> shortcuts)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        shortcuts.AddRange(SafeEnumerate(directory, path => Directory.EnumerateFiles(path, "*.lnk"), "app shortcuts"));
        shortcuts.AddRange(SafeEnumerate(
            directory,
            path => Directory.EnumerateFiles(path, "*.url").Where(IsGameOrApp),
            "app links"));
        foreach (var subdirectory in SafeEnumerate(directory, Directory.EnumerateDirectories, "app subdirectories"))
        {
            FindShortcuts(subdirectory, shortcuts);
        }
    }

    // Steam and other game stores add links such as "steam://rungameid/570". Links to websites are not apps.
    private static bool IsGameOrApp(string urlFile)
    {
        var url = File.ReadLines(urlFile).FirstOrDefault(line => line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))?[4..].Trim();
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme is not ("http" or "https" or "file" or "microsoft-edge" or "mailto");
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
