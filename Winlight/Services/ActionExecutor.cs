using System.Diagnostics;

using Serilog;
using Winlight.Models;
using Windows.ApplicationModel.DataTransfer;

namespace Winlight.Services;

public interface ISearchResultActionService
{
    void Execute(SearchResult result);

    void RevealInExplorer(SearchResult result);

    void CopyPath(SearchResult result);
}

public sealed class ActionExecutor : ISearchResultActionService
{
    public void Execute(SearchResult result)
    {
        if (string.IsNullOrEmpty(result.Path))
        {
            return;
        }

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

        try
        {
            Process.Start(processStartInfo);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to execute path: {Path}", result.Path);
        }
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
