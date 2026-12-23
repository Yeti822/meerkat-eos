using System.IO;

namespace Canon70DWebcam.App.Services;

internal static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MeerkatEOS");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");

    public static string LogsDirectory { get; } = Path.Combine(Root, "logs");

    public static string UpdateDirectory { get; } = Path.Combine(Root, "updates");

    public static string DiagnosticsDirectory { get; } = Path.Combine(Root, "diagnostics");
}
