using System;
using System.Diagnostics;
using System.IO;
using Serilog;

namespace Winlight.Services;

public interface ILogFileService
{
    string LogFolder { get; }

    void OpenLogsFolder();

    void ClearLogs();
}

public sealed class LogFileService : ILogFileService
{
    public string LogFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Winlight", "Logs");

    public void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            Process.Start(new ProcessStartInfo { FileName = LogFolder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to open logs folder");
        }
    }

    public void ClearLogs()
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            foreach (var file in Directory.GetFiles(LogFolder, "*.log"))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to delete log file {File}", file);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to clear logs folder");
        }
    }
}
