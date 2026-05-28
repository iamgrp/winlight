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
            try { Process.Start(psi); } catch { }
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
            try { Process.Start(psi); } catch { }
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
