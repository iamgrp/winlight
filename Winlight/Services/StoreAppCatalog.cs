using System.Runtime.InteropServices;
using Serilog;

namespace Winlight.Services;

public sealed record StoreApp(string Name, string AppUserModelId);

public interface IStoreAppCatalog
{
    /// <summary>Returns null when the apps could not be listed.</summary>
    IReadOnlyList<StoreApp>? GetApps();
}

/// <summary>
/// Lists packaged apps such as Calculator, which have no Start Menu shortcut, from the shell's Applications folder.
/// </summary>
public sealed class ShellStoreAppCatalog : IStoreAppCatalog
{
    public IReadOnlyList<StoreApp>? GetApps()
    {
        IReadOnlyList<StoreApp>? apps = null;
        var thread = new Thread(() =>
        {
            try
            {
                apps = ReadApplicationsFolder();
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

                // Only packaged apps have ids of the form "PackageFamily!App"; the rest already have shortcuts.
                if (!string.IsNullOrWhiteSpace(name) && id?.Contains('!') == true)
                {
                    apps.Add(new StoreApp(name, id));
                }
            }

            return apps;
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }
}
