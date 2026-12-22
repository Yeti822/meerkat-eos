using System.IO;

namespace Canon70DWebcam.App.Services;

/// <summary>A deliberately small append-only log. It helps diagnose camera/SDK issues
/// without requiring the user to attach a debugger.</summary>
internal static class AppLog
{
    private static readonly object Gate = new();
    private const long MaxLogBytes = 1_500_000;

    public static string LogFile => Path.Combine(AppPaths.LogsDirectory, "app.log");

    public static void Write(string category, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogsDirectory);
                RotateIfNeeded();

                string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{category}] {message}{Environment.NewLine}";
                File.AppendAllText(LogFile, line);
            }
        }
        catch
        {
            // Logging must never break the application.
        }
    }

    public static void WriteException(string category, Exception exception)
    {
        Write(category, $"{exception.GetType().Name}: {exception.Message}{Environment.NewLine}{exception}");
    }

    private static void RotateIfNeeded()
    {
        if (!File.Exists(LogFile))
        {
            return;
        }

        var info = new FileInfo(LogFile);
        if (info.Length < MaxLogBytes)
        {
            return;
        }

        string old = Path.Combine(Path.GetDirectoryName(LogFile)!, "app.old.log");
        File.Move(LogFile, old, overwrite: true);
    }
}
