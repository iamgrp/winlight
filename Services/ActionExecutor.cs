using System.Diagnostics;
using Winlight.Models;
using Windows.ApplicationModel.DataTransfer;

namespace Winlight.Services;

public static class ActionExecutor
{
    public static void Execute(SearchResult result)
    {
        if (!string.IsNullOrEmpty(result.Path))
        {
            var psi = new ProcessStartInfo
            {
                FileName = result.Path,
                UseShellExecute = true
            };
            try { Process.Start(psi); } catch (System.Exception ex) { Serilog.Log.Error(ex, "Failed to execute path: {Path}", result.Path); }
        }
    }

    public static void RevealInExplorer(SearchResult result)
    {
        if (!string.IsNullOrEmpty(result.Path))
        {
            var psi = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{result.Path}\"",
                UseShellExecute = true
            };
            try { Process.Start(psi); } catch (System.Exception ex) { Serilog.Log.Error(ex, "Failed to reveal path in explorer: {Path}", result.Path); }
        }
    }

    public static void CopyPath(SearchResult result)
    {
        if (!string.IsNullOrEmpty(result.Path))
        {
            var dataPackage = new DataPackage();
            dataPackage.SetText(result.Path);
            Clipboard.SetContent(dataPackage);
        }
    }
}
