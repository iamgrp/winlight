using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Winlight;

/// <summary>
/// Replaces the entry point WinUI generates, so a second launch can hand over before any UI is created.
/// </summary>
internal static class Program
{
    /// <summary>Set when Windows starts Winlight at sign-in, so it waits in the tray instead of opening.</summary>
    public const string BackgroundArgument = "--background";

    private const int AnyProcess = -1;

    [STAThread]
    private static void Main(string[] args)
    {
        // Windows only lets the program the user just started take focus, so pass that right to the running instance.
        AllowSetForegroundWindow(AnyProcess);
        using var instance = SingleInstanceGuard.TryAcquire(AppDataPaths.FolderName);
        if (instance == null)
        {
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App(instance, startHidden: args.Contains(BackgroundArgument));
        });
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
