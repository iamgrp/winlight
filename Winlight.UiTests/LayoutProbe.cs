using System.IO.Pipes;
using System.Reflection;
using System.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Winlight.UiTests;

/// <summary>
/// Runs inside Winlight.exe and describes its window to the tests. UI Automation cannot see colors, transparency or corners.
/// </summary>
internal static class LayoutProbe
{
    public const string PipeVariable = "WINLIGHT_LAYOUT_PIPE";

    public static void Start(string pipeName)
        => new Thread(() => Serve(pipeName)) { IsBackground = true, Name = "Layout probe" }.Start();

    /// <summary>Asks a running Winlight what its window looks like in a theme. Called by the tests.</summary>
    public static string Read(string pipeName, string theme)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut);
        pipe.Connect(TimeSpan.FromSeconds(10));
        pipe.Write(Encoding.UTF8.GetBytes(theme + "\n"));
        using var reader = new StreamReader(pipe, leaveOpen: true);
        return reader.ReadToEnd();
    }

    private static void Serve(string pipeName)
    {
        while (true)
        {
            using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut);
            pipe.WaitForConnection();
            using var reader = new StreamReader(pipe, leaveOpen: true);
            var theme = Enum.Parse<ElementTheme>(reader.ReadLine()!);
            pipe.Write(Encoding.UTF8.GetBytes(DescribeAsync(theme).GetAwaiter().GetResult()));
            pipe.WaitForPipeDrain();
        }
    }

    private static Task<string> DescribeAsync(ElementTheme theme)
    {
        var description = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var window = (Window)typeof(App).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Application.Current)!;
        window.DispatcherQueue.TryEnqueue(() =>
        {
            var root = (FrameworkElement)window.Content;
            root.RequestedTheme = theme;

            // Lets the new theme and any pending layout take effect first.
            window.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                try
                {
                    root.UpdateLayout();
                    description.SetResult(LayoutDescriber.Describe(root));
                }
                catch (Exception ex)
                {
                    description.SetResult($"The window could not be described: {ex}");
                }
            });
        });
        return description.Task;
    }
}
