using System.Reflection;
using System.Runtime.InteropServices;

namespace Canon70DWebcam.Core.Interop;

/// <summary>Result of looking for and preloading Canon's EDSDK.</summary>
public sealed record EdsdkStatus(bool IsAvailable, string? Directory, string? Error);

/// <summary>
/// Locates EDSDK.dll and hooks it up to the P/Invoke calls in <see cref="EdsdkNative"/>.
/// The Windows x64 EDSDK runtime is bundled in the app's EDSDK folder and is loaded
/// automatically at startup; an explicit folder can still be supplied by the user.
/// </summary>
public static class EdsdkRuntime
{
    private static readonly object Gate = new();
    private static string? _preferredDirectory;
    private static IntPtr _libraryHandle;
    private static string? _loadedDirectory;
    private static bool _resolverRegistered;

    /// <summary>Sets an explicit directory chosen by the user, in addition to the built-in search locations.</summary>
    public static void Configure(string? directory)
    {
        lock (Gate)
        {
            _preferredDirectory = string.IsNullOrWhiteSpace(directory) ? null : directory;
        }
    }

    public static string? FindSdkDirectory()
    {
        lock (Gate)
        {
            return FindSdkDirectoryCore();
        }
    }

    /// <summary>Loads EDSDK.dll if needed. Must succeed before any EDSDK function is called.</summary>
    public static bool EnsureLoaded(out string? error)
    {
        lock (Gate)
        {
            if (_libraryHandle != IntPtr.Zero)
            {
                error = null;
                return true;
            }

            string? directory = FindSdkDirectoryCore();
            if (directory is null)
            {
                error = "Canon's EDSDK.dll was not found. Meerkat EOS ships with the Windows x64 EDSDK in its EDSDK folder; reinstall the app if that folder is missing, or use Locate SDK folder.";
                return false;
            }

            string path = Path.Combine(directory, "EDSDK.dll");
            try
            {
                // EDSDK is a group of DLLs that expect to sit together. SetDllDirectory
                // makes Windows find its companion DLLs in the selected folder.
                NativeMethods.SetDllDirectory(directory);

                if (!NativeLibrary.TryLoad(path, out IntPtr handle))
                {
                    error = $"EDSDK.dll exists in '{directory}', but Windows could not load it. Make sure every DLL from Canon's Windows 64-bit EDSDK folder is present and not blocked by SmartScreen/antivirus. Win32 error: {Marshal.GetLastWin32Error()}.";
                    return false;
                }

                _libraryHandle = handle;
                _loadedDirectory = directory;

                if (!_resolverRegistered)
                {
                    NativeLibrary.SetDllImportResolver(typeof(EdsdkNative).Assembly, ResolveEdsdk);
                    _resolverRegistered = true;
                }

                error = null;
                return true;
            }
            catch (Exception ex) when (ex is BadImageFormatException or DllNotFoundException or FileLoadException)
            {
                error = $"Could not load EDSDK from '{directory}': {ex.Message}";
                return false;
            }
        }
    }

    /// <summary>Returns whether the SDK is available, without throwing.</summary>
    public static EdsdkStatus GetStatus()
    {
        bool ok = EnsureLoaded(out string? error);
        lock (Gate)
        {
            return new EdsdkStatus(ok, _loadedDirectory ?? FindSdkDirectoryCore(), error);
        }
    }

    private static string? FindSdkDirectoryCore()
    {
        if (_libraryHandle != IntPtr.Zero && _loadedDirectory is not null)
        {
            return _loadedDirectory;
        }

        var candidates = new List<string?>
        {
            _preferredDirectory,
            Environment.GetEnvironmentVariable("CANON_EDSDK_DIR"),
            Path.Combine(AppContext.BaseDirectory, "EDSDK"),
            AppContext.BaseDirectory,
            Path.Combine(AppContext.BaseDirectory, "EDSDK", "x64"),
        };

        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            try
            {
                string full = Path.GetFullPath(candidate);
                if (File.Exists(Path.Combine(full, "EDSDK.dll")))
                {
                    return full;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
            {
                // A malformed path is simply skipped.
            }
        }

        return null;
    }

    private static IntPtr ResolveEdsdk(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (string.Equals(libraryName, EdsdkNative.DllName, StringComparison.OrdinalIgnoreCase))
        {
            return _libraryHandle;
        }

        return IntPtr.Zero;
    }
}
