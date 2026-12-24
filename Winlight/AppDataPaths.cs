namespace Winlight;

internal static class AppDataPaths
{
    /// <summary>
    /// Names a separate set of data, so that tests can run next to the user's own Winlight without touching it.
    /// </summary>
    private const string ProfileVariable = "WINLIGHT_PROFILE";

    public static string FolderName { get; } = Environment.GetEnvironmentVariable(ProfileVariable) is { Length: > 0 } profile
        ? $"Winlight-{profile}"
        : "Winlight";

    /// <summary>Holds the search index.</summary>
    public static string LocalFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        FolderName);

    /// <summary>Holds settings and logs.</summary>
    public static string RoamingFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        FolderName);
}
