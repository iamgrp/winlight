using System.Diagnostics;
using System.Reflection.PortableExecutable;
using Microsoft.Win32;
using Serilog;

namespace Winlight.Services;

public sealed record InstalledProgram(string Name, string Path);

public interface IInstalledProgramCatalog
{
    /// <summary>Returns null when the programs could not be listed.</summary>
    IReadOnlyList<InstalledProgram>? GetPrograms();
}

/// <summary>
/// Lists the programs behind the "Installed apps" page in Windows Settings. Finds the ones that have no Start Menu shortcut.
/// </summary>
public sealed class RegistryInstalledProgramCatalog : IInstalledProgramCatalog
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    // The registered program is often the uninstaller, or a downloaded setup file, instead of the app itself.
    private static readonly string[] SetupWords = ["unins", "install", "setup", "update", "redist"];

    public IReadOnlyList<InstalledProgram>? GetPrograms()
    {
        try
        {
            var programs = new List<InstalledProgram>();
            AddPrograms(RegistryHive.CurrentUser, RegistryView.Default, programs);
            AddPrograms(RegistryHive.LocalMachine, RegistryView.Registry64, programs);
            AddPrograms(RegistryHive.LocalMachine, RegistryView.Registry32, programs);
            return programs.DistinctBy(program => program.Path, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to list installed programs");
            return null;
        }
    }

    /// <summary>Returns null unless the entry clearly points to an app with a window.</summary>
    internal static InstalledProgram? Create(string? displayName, string? displayIcon, string? installLocation)
    {
        var path = GetProgramPath(displayIcon);
        if (string.IsNullOrWhiteSpace(displayName) || path == null || IsSetupFile(path) || !IsInside(path, installLocation))
        {
            return null;
        }

        if (!File.Exists(path) || !HasWindow(path))
        {
            return null;
        }

        // The description is the plain name, without the version or "(User)" that installers add to theirs.
        var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
        var name = string.IsNullOrEmpty(description) || Path.HasExtension(description) ? displayName.Trim() : description;
        return HasSetupWord(name) ? null : new InstalledProgram(name, path);
    }

    private static void AddPrograms(RegistryHive hive, RegistryView view, List<InstalledProgram> programs)
    {
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var uninstall = root.OpenSubKey(UninstallKey);
        foreach (var name in uninstall?.GetSubKeyNames() ?? [])
        {
            if (TryRead(uninstall!, name) is { } program)
            {
                programs.Add(program);
            }
        }
    }

    /// <summary>
    /// Any installer can write anything here, or lock its entry. One bad entry must not hide the other programs.
    /// </summary>
    internal static InstalledProgram? TryRead(RegistryKey uninstall, string name)
    {
        try
        {
            using var entry = uninstall.OpenSubKey(name);
            return entry == null || entry.GetValue("SystemComponent") is 1
                ? null
                : Create(ReadText(entry, "DisplayName"), ReadText(entry, "DisplayIcon"), ReadText(entry, "InstallLocation"));
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Skipped installed program {Name}", name);
            return null;
        }
    }

    // Some installers store text with an extra terminator, which .NET returns as part of the text.
    private static string? ReadText(RegistryKey entry, string name) => (entry.GetValue(name) as string)?.Split('\0')[0];

    // DisplayIcon looks like "C:\App\App.exe,0", with or without the quotes and the icon number.
    private static string? GetProgramPath(string? displayIcon)
    {
        var path = displayIcon?.Trim() ?? string.Empty;
        var comma = path.LastIndexOf(',');
        if (comma > 0 && int.TryParse(path[(comma + 1)..], out _))
        {
            path = path[..comma];
        }

        path = path.Trim().Trim('"');
        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(path)
            ? Path.GetFullPath(path)
            : null;
    }

    private static bool IsInside(string path, string? installLocation)
    {
        var folder = installLocation?.Trim().Trim('"');
        return string.IsNullOrEmpty(folder)
            || !Path.IsPathFullyQualified(folder)
            || DiscoveryRoots.IsUnderNormalizedRoot(path, DiscoveryRoots.NormalizeRoot(folder));
    }

    // Windows keeps setup files in "Package Cache" for repairs, and programs that only hold an icon in "Windows\Installer".
    private static bool IsSetupFile(string path)
        => HasSetupWord(Path.GetFileName(path))
            || path.Contains(@"\Package Cache\", StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\Windows\Installer\", StringComparison.OrdinalIgnoreCase);

    private static bool HasSetupWord(string name)
        => SetupWords.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static bool HasWindow(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new PEReader(stream);
        return reader.PEHeaders.PEHeader?.Subsystem == Subsystem.WindowsGui;
    }
}
