using System;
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
        if (!string.IsNullOrEmpty(result.Path))
        {
            var psi = new ProcessStartInfo
            {
                FileName = result.Path,
                UseShellExecute = true
            };

            try
            {
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to execute path: {Path}", result.Path);
            }
        }
    }

    public void RevealInExplorer(SearchResult result)
    {
        if (!string.IsNullOrEmpty(result.Path))
        {
            var psi = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{result.Path}\"",
                UseShellExecute = true
            };

            try
            {
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to reveal path in explorer: {Path}", result.Path);
            }
        }
    }

    public void CopyPath(SearchResult result)
    {
        if (!string.IsNullOrEmpty(result.Path))
        {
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
}
