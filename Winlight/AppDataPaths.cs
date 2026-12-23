namespace Winlight;

internal static class AppDataPaths
{
    private const string FolderName = "Winlight";

    /// <summary>Holds the search index.</summary>
    public static string LocalFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        FolderName);

    /// <summary>Holds settings and logs.</summary>
    public static string RoamingFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        FolderName);
}
