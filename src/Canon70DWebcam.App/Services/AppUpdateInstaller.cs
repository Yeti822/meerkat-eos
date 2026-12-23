using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;

namespace Canon70DWebcam.App.Services;

/// <summary>
/// The second stage of the updater. It runs from the extracted new version, waits for the
/// old app process to exit, copies the new files over the application folder, and restarts
/// the app. It is invoked as MeerkatEOS.exe --apply-update.
/// </summary>
internal static class AppUpdateInstaller
{
    public static bool TryHandleApplyUpdate(string[] args)
    {
        int index = FindArgument(args, "--apply-update");
        if (index < 0)
        {
            return false;
        }

        try
        {
            ApplyUpdate(args, index);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Apply update", ex);
            MessageBox.Show(
                $"The Meerkat EOS update could not be installed:\n\n{ex.Message}\n\n" +
                "Launch Meerkat EOS manually. If OBS was open, close it and try " +
                "Check for updates again.",
                "Meerkat EOS update",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        return true;
    }

    public static void ScheduleCleanupFromCommandLine(string[] args)
    {
        string? cleanupPath = GetArgumentValue(args, "--cleanup-update-dir");
        if (string.IsNullOrWhiteSpace(cleanupPath))
        {
            return;
        }

        string fullPath;
        string updatesRoot;
        try
        {
            fullPath = Path.GetFullPath(cleanupPath).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            updatesRoot = Path.GetFullPath(AppPaths.UpdateDirectory).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return;
        }

        string prefix = updatesRoot + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            fullPath.Equals(updatesRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _ = Task.Run(
            async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    try
                    {
                        if (Directory.Exists(fullPath))
                        {
                            Directory.Delete(fullPath, recursive: true);
                        }

                        return;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        await Task.Delay(500);
                    }
                }
            });
    }

    private static void ApplyUpdate(string[] args, int index)
    {
        if (index + 3 >= args.Length)
        {
            throw new AppUpdateException("The update helper received incomplete arguments.");
        }

        if (!int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int parentPid))
        {
            throw new AppUpdateException("The update helper received an invalid process id.");
        }

        string targetDirectory = NormalizeDirectory(args[index + 2]);
        string stagingDirectory = NormalizeDirectory(args[index + 3]);
        string updatesRoot = NormalizeDirectory(AppPaths.UpdateDirectory);

        if (!stagingDirectory.StartsWith(
                updatesRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) ||
            stagingDirectory.Equals(updatesRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppUpdateException("The update staging folder is outside the Meerkat EOS update folder.");
        }

        if (targetDirectory.Equals(stagingDirectory, StringComparison.OrdinalIgnoreCase) ||
            targetDirectory.StartsWith(stagingDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            stagingDirectory.StartsWith(targetDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppUpdateException("The update staging folder cannot overlap the application folder.");
        }

        if (!File.Exists(Path.Combine(stagingDirectory, "MeerkatEOS.exe")))
        {
            throw new AppUpdateException("The update staging folder does not contain MeerkatEOS.exe.");
        }

        if (!Directory.Exists(targetDirectory) ||
            !File.Exists(Path.Combine(targetDirectory, "MeerkatEOS.exe")))
        {
            throw new AppUpdateException("The current Meerkat EOS application folder could not be found.");
        }

        WaitForOldProcess(parentPid);
        AppLog.Write("Update", $"Copying staged update into {targetDirectory}.");

        int changedFiles = CopyDirectory(stagingDirectory, targetDirectory);
        AppLog.Write("Update", $"Applied update; {changedFiles} file(s) changed.");

        StartApplication(targetDirectory, stagingDirectory);
    }

    private static void WaitForOldProcess(int parentPid)
    {
        try
        {
            using Process parent = Process.GetProcessById(parentPid);
            if (!parent.WaitForExit(60000))
            {
                throw new AppUpdateException(
                    "The previous Meerkat EOS process did not exit in time. The update was not installed.");
            }
        }
        catch (ArgumentException)
        {
            // The old process has already exited.
        }
    }

    private static int CopyDirectory(string stagingDirectory, string targetDirectory)
    {
        int changedFiles = 0;
        string targetPrefix = targetDirectory + Path.DirectorySeparatorChar;

        foreach (string sourceFile in Directory.EnumerateFiles(
                     stagingDirectory,
                     "*",
                     SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(stagingDirectory, sourceFile);
            string destination = Path.GetFullPath(Path.Combine(targetDirectory, relative));
            if (!destination.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new AppUpdateException("The update contained an invalid file path.");
            }

            if (File.Exists(destination) && AppUpdateService.FilesEqual(sourceFile, destination))
            {
                continue;
            }

            string? destinationDirectory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrWhiteSpace(destinationDirectory))
            {
                Directory.CreateDirectory(destinationDirectory);
            }

            CopyWithRetry(sourceFile, destination);
            changedFiles++;
        }

        return changedFiles;
    }

    private static void CopyWithRetry(string source, string destination)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Copy(source, destination, overwrite: true);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 5)
            {
                Thread.Sleep(300);
            }
        }
    }

    private static void StartApplication(string targetDirectory, string stagingDirectory)
    {
        string executable = Path.Combine(targetDirectory, "MeerkatEOS.exe");
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = targetDirectory,
            UseShellExecute = true,
        };
        startInfo.ArgumentList.Add("--cleanup-update-dir");
        startInfo.ArgumentList.Add(stagingDirectory);

        if (Process.Start(startInfo) is null)
        {
            throw new AppUpdateException("The updated Meerkat EOS could not be started.");
        }
    }

    private static string NormalizeDirectory(string path) =>
        Path.GetFullPath(path).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);

    private static int FindArgument(string[] args, string name)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static string? GetArgumentValue(string[] args, string name)
    {
        int index = FindArgument(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
