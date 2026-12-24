using Winlight.UiTests;

/// <summary>
/// .NET runs this inside Winlight.exe before the app starts, because the tests name this assembly in DOTNET_STARTUP_HOOKS.
/// It has to have this name and no namespace.
/// </summary>
internal static class StartupHook
{
    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable(LayoutProbe.PipeVariable) is { Length: > 0 } pipeName)
        {
            LayoutProbe.Start(pipeName);
        }
    }
}
