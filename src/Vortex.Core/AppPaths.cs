namespace Vortex.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VORTEX",
        "NetworkMonitorLite");

    public static string DatabasePath => Path.Combine(Root, "history.db");

    public static string LogPath => Path.Combine(Root, "app.log");

    public static void EnsureRoot() => Directory.CreateDirectory(Root);
}
