using System.Runtime.InteropServices;
using Serilog;

namespace Winlight.Services;

/// <param name="TargetPath">The program it opens. Null for packaged apps.</param>
public sealed record StoreApp(string Name, string AppUserModelId, string? TargetPath = null);

public interface IStoreAppCatalog
{
    /// <summary>Returns null when the apps could not be listed.</summary>
    IReadOnlyList<StoreApp>? GetApps();
}

/// <summary>
/// Lists every app in the Start menu from the shell's Applications folder. That includes packaged apps such as Calculator,
/// and desktop apps such as Docker Desktop, that have no shortcut in the Start Menu folders.
/// </summary>
public sealed class ShellStoreAppCatalog : IStoreAppCatalog
{
    // Two reads at the same time get the same shell object, and the first to finish would release it under the other.
    private static readonly Lock OneAtATime = new();

    public IReadOnlyList<StoreApp>? GetApps()
    {
        IReadOnlyList<StoreApp>? apps = null;
        var thread = new Thread(() =>
        {
            try
            {
                lock (OneAtATime)
                {
                    apps = ReadApplicationsFolder();
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to list Store apps");
            }
        })
        {
            IsBackground = true,
            Name = "Winlight Store apps"
        };

        // Shell objects require a single-threaded apartment.
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return apps;
    }

    private static List<StoreApp>? ReadApplicationsFolder()
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType == null)
        {
            return null;
        }

        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            var folder = shell.NameSpace("shell:AppsFolder");
            if (folder == null)
            {
                return null;
            }

            var apps = new List<StoreApp>();
            foreach (var item in folder.Items())
            {
                string? name = item.Name;
                string? id = item.Path;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                // Only packaged apps have ids of the form "PackageFamily!App".
                if (id.Contains('!'))
                {
                    apps.Add(new StoreApp(name, id));
                    continue;
                }

                string? target = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                if (!IsWebLink(id) && !IsWebLink(target))
                {
                    apps.Add(new StoreApp(name, id, target?.Trim('"')));
                }
            }

            return apps;
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }

    // Installers also add links to their website or manual.
    private static bool IsWebLink(string? target) => target?.Contains("://", StringComparison.Ordinal) == true;
}
