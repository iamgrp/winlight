using System.Diagnostics;
using Microsoft.Win32;
using Serilog;

namespace Winlight.Services;

public interface IStartupRegistrationService
{
    void SetRunAtStartup(bool enable);
}

public sealed class RegistryStartupRegistrationService : IStartupRegistrationService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "Winlight";

    public void SetRunAtStartup(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key == null)
            {
                Log.Warning("Startup registry key was not available");
                return;
            }

            if (enable)
            {
                var exePath = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath) && exePath.EndsWith("Winlight.exe", StringComparison.OrdinalIgnoreCase))
                {
                    // Windows treats this as a command line, so a path with spaces has to be quoted.
                    key.SetValue(AppName, $"\"{exePath}\" {Program.BackgroundArgument}");
                }
                else
                {
                    Log.Warning("Startup registration skipped because process path was not Winlight.exe: {Path}", exePath);
                }
            }
            else
            {
                key.DeleteValue(AppName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to update startup registry value to {Enable}", enable);
        }
    }
}
