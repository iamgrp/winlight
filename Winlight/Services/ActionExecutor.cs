using System.ComponentModel;
using System.Diagnostics;

using Serilog;
using Winlight.Models;
using Windows.ApplicationModel.DataTransfer;

namespace Winlight.Services;

public enum AdminLaunch
{
    Opened,

    /// <summary>The user answered No when Windows asked.</summary>
    Declined,
    NotSupported,
    Failed
}

public interface ISearchResultActionService
{
    void Execute(SearchResult result);

    /// <summary>Can take a moment, so call it on a background thread.</summary>
    bool CanRunAsAdmin(SearchResult result);

    /// <summary>Waits until the user has answered Windows' question, so call it on a background thread.</summary>
    AdminLaunch RunAsAdmin(SearchResult result);

    void RevealInExplorer(SearchResult result);

    void CopyPath(SearchResult result);
}

public sealed class ActionExecutor : ISearchResultActionService
{
    private const int ErrorCancelled = 1223;

    public void Execute(SearchResult result)
    {
        if (string.IsNullOrEmpty(result.Path))
        {
            return;
        }

        try
        {
            Process.Start(CreateStartInfo(result));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to execute path: {Path}", result.Path);
        }
    }

    public bool CanRunAsAdmin(SearchResult result) => AdminSupport.CanRunAsAdmin(result);

    public AdminLaunch RunAsAdmin(SearchResult result)
    {
        if (!CanRunAsAdmin(result))
        {
            return AdminLaunch.NotSupported;
        }

        var processStartInfo = CreateStartInfo(result);
        processStartInfo.Verb = AdminSupport.Verb;
        try
        {
            Process.Start(processStartInfo);
            return AdminLaunch.Opened;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return AdminLaunch.Declined;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to run as administrator: {Path}", result.Path);
            return AdminLaunch.Failed;
        }
    }

    private static ProcessStartInfo CreateStartInfo(SearchResult result)
    {
        var processStartInfo = new ProcessStartInfo
        {
            FileName = result.Path,
            UseShellExecute = true
        };
        if (result.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            // Programs may look for their files in the current folder, which would otherwise be Winlight's.
            processStartInfo.WorkingDirectory = Path.GetDirectoryName(result.Path);
        }

        return processStartInfo;
    }

    public void RevealInExplorer(SearchResult result)
    {
        if (string.IsNullOrEmpty(result.Path))
        {
            return;
        }

        // Store apps have no file to select, so show the Applications folder instead.
        var isStoreApp = result.Path.StartsWith(IndexedItemFactory.StoreAppPathPrefix, StringComparison.OrdinalIgnoreCase);
        var processStartInfo = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = isStoreApp ? "shell:AppsFolder" : $"/select,\"{result.Path}\"",
            UseShellExecute = true
        };

        try
        {
            Process.Start(processStartInfo);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to reveal path in explorer: {Path}", result.Path);
        }
    }

    public void CopyPath(SearchResult result)
    {
        if (string.IsNullOrEmpty(result.Path))
        {
            return;
        }

        try
        {
            var dataPackage = new DataPackage();
            dataPackage.SetText(result.Path);
            Clipboard.SetContent(dataPackage);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to copy path to clipboard: {Path}", result.Path);
        }
    }
}
