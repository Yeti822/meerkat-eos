using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Canon70DWebcam.Core.Updates;

namespace Canon70DWebcam.App.Services;

internal sealed record AppReleaseInfo(
    Version Version,
    string TagName,
    string Name,
    Uri ZipUri,
    Uri Sha256Uri);

internal sealed record UpdateCheckResult(
    Version CurrentVersion,
    AppReleaseInfo? Release)
{
    public bool IsUpdateAvailable => Release is not null;
}

internal sealed record PreparedUpdate(
    Version Version,
    string StagingDirectory,
    string TargetDirectory);

internal sealed class AppUpdateException : Exception
{
    public AppUpdateException(string message)
        : base(message)
    {
    }

    public AppUpdateException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Checks GitHub Releases for Meerkat EOS, downloads the release asset and checksum,
/// verifies the SHA-256, and prepares a staged copy for <see cref="AppUpdateInstaller"/>.
/// </summary>
internal static class AppUpdateService
{
    public const string RepositoryUrl = "https://github.com/Yeti822/meerkat-eos";
    public const string ReleasesPageUrl = "https://github.com/Yeti822/meerkat-eos/releases";

    private const string LatestReleaseUrl = "https://api.github.com/repos/Yeti822/meerkat-eos/releases/latest";
    private const string ZipAssetName = "MeerkatEOS-win-x64.zip";
    private const string ShaAssetName = "MeerkatEOS-win-x64.zip.sha256";

    private static readonly HttpClient Client = CreateClient();

    public static Version CurrentVersion
    {
        get
        {
            Version? assemblyVersion = Assembly.GetEntryAssembly()?.GetName().Version;
            return ReleaseVersion.Normalize(assemblyVersion ?? new Version(0, 0, 0, 0));
        }
    }

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(20),
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(10),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MeerkatEOS-Updater/1.0");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        Version current = CurrentVersion;

        using HttpResponseMessage response = await Client.GetAsync(LatestReleaseUrl, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new UpdateCheckResult(current, Release: null);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new AppUpdateException(
                $"GitHub returned HTTP {(int)response.StatusCode} while checking for updates.");
        }

        GitHubRelease? latest = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken: cancellationToken);
        if (latest is null || string.IsNullOrWhiteSpace(latest.TagName))
        {
            throw new AppUpdateException("GitHub returned an unrecognized release response.");
        }

        if (!ReleaseVersion.TryParseTag(latest.TagName, out Version latestVersion))
        {
            throw new AppUpdateException($"The latest release tag '{latest.TagName}' is not a version number.");
        }

        if (latest.Draft || latest.Prerelease || !ReleaseVersion.IsNewer(latestVersion, current))
        {
            return new UpdateCheckResult(current, Release: null);
        }

        GitHubAsset? zipAsset = FindAsset(latest.Assets, ZipAssetName);
        GitHubAsset? shaAsset = FindAsset(latest.Assets, ShaAssetName);
        if (zipAsset is null || shaAsset is null)
        {
            throw new AppUpdateException(
                $"The latest release does not contain both {ZipAssetName} and {ShaAssetName}.");
        }

        Uri? zipUri = TryGetHttpsUri(zipAsset.BrowserDownloadUrl);
        Uri? shaUri = TryGetHttpsUri(shaAsset.BrowserDownloadUrl);
        if (zipUri is null || shaUri is null)
        {
            throw new AppUpdateException("The latest release has an invalid download URL.");
        }

        AppLog.Write("Update", $"Found Meerkat EOS {ReleaseVersion.Format(latestVersion)} (current {ReleaseVersion.Format(current)}).");
        return new UpdateCheckResult(
            current,
            new AppReleaseInfo(
                latestVersion,
                latest.TagName,
                latest.Name ?? latest.TagName,
                zipUri,
                shaUri));
    }

    public static async Task<PreparedUpdate> PrepareAsync(
        AppReleaseInfo release,
        IProgress<double?>? progress,
        CancellationToken cancellationToken = default)
    {
        string versionLabel = ReleaseVersion.Format(release.Version);
        string updatesRoot = AppPaths.UpdateDirectory;
        string workRoot = Path.Combine(updatesRoot, "v" + versionLabel);

        // A previous failed attempt is disposable; this release will be downloaded fresh.
        if (Directory.Exists(workRoot))
        {
            Directory.Delete(workRoot, recursive: true);
        }

        Directory.CreateDirectory(workRoot);
        string zipPath = Path.Combine(workRoot, ZipAssetName);
        string shaPath = Path.Combine(workRoot, ShaAssetName);
        string stagingRoot = Path.Combine(workRoot, "staging");

        await DownloadToFileAsync(release.ZipUri, zipPath, progress, cancellationToken);
        string shaText = await Client.GetStringAsync(release.Sha256Uri, cancellationToken);
        File.WriteAllText(shaPath, shaText);
        string expectedHash = ParseSha256(shaText);
        AppLog.Write("Update", $"Downloaded {ZipAssetName} for v{versionLabel}.");

        await Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                VerifySha256(zipPath, expectedHash);

                if (Directory.Exists(stagingRoot))
                {
                    Directory.Delete(stagingRoot, recursive: true);
                }

                ZipFile.ExtractToDirectory(zipPath, stagingRoot, overwriteFiles: true);
                TryDeleteFile(zipPath);
                TryDeleteFile(shaPath);
            },
            cancellationToken);

        string stagedExe = FindStagedExecutable(stagingRoot, release.Version);
        string stagingDirectory = Path.GetDirectoryName(stagedExe)
            ?? throw new AppUpdateException("The update archive had an invalid application folder.");

        if (!File.Exists(Path.Combine(stagingDirectory, "EDSDK", "EDSDK.dll")))
        {
            throw new AppUpdateException("The update archive is missing the bundled EDSDK files.");
        }

        if (!File.Exists(Path.Combine(stagingDirectory, "VirtualCamera", "UnityCaptureFilter64.dll")))
        {
            throw new AppUpdateException("The update archive is missing the virtual-camera filter.");
        }

        string targetDirectory = AppContext.BaseDirectory.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);

        if (AnyDifferentFile(
                Path.Combine(stagingDirectory, "VirtualCamera"),
                Path.Combine(targetDirectory, "VirtualCamera")) &&
            Process.GetProcessesByName("obs64").Length > 0)
        {
            throw new AppUpdateException(
                "OBS Studio is running and this update includes a new virtual-camera filter. " +
                "Close OBS completely, then click Check for updates again.");
        }

        AppLog.Write("Update", $"Prepared Meerkat EOS v{versionLabel} in {stagingDirectory}.");
        return new PreparedUpdate(release.Version, stagingDirectory, targetDirectory);
    }

    public static void LaunchUpdate(PreparedUpdate prepared)
    {
        string helperExe = Path.Combine(prepared.StagingDirectory, "MeerkatEOS.exe");
        if (!File.Exists(helperExe))
        {
            throw new AppUpdateException("The update staging copy does not contain MeerkatEOS.exe.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = helperExe,
            WorkingDirectory = prepared.StagingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        startInfo.ArgumentList.Add("--apply-update");
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add(prepared.TargetDirectory);
        startInfo.ArgumentList.Add(prepared.StagingDirectory);

        Process? helper = Process.Start(startInfo);
        if (helper is null)
        {
            throw new AppUpdateException("The update helper could not be started.");
        }

        AppLog.Write("Update", $"Started the update helper for v{ReleaseVersion.Format(prepared.Version)}.");
    }

    private static GitHubAsset? FindAsset(IReadOnlyList<GitHubAsset>? assets, string name) =>
        assets?.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    private static Uri? TryGetHttpsUri(string? value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) &&
               uri.Scheme == Uri.UriSchemeHttps
            ? uri
            : null;
    }

    private static async Task DownloadToFileAsync(
        Uri uri,
        string path,
        IProgress<double?>? progress,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await Client.GetAsync(
            uri,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength;
        await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            useAsync: true);

        byte[] buffer = new byte[81920];
        long readBytes = 0;
        int lastReportedPercent = -1;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            readBytes += read;

            if (totalBytes is > 0)
            {
                int percent = (int)Math.Floor(readBytes * 100.0 / totalBytes.Value);
                if (percent != lastReportedPercent)
                {
                    lastReportedPercent = percent;
                    progress?.Report(Math.Min(100, percent));
                }
            }
        }

        if (totalBytes is > 0)
        {
            progress?.Report(100);
        }
    }

    private static string ParseSha256(string text)
    {
        foreach (string token in text.Split(
                     [' ', '\t', '\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length == 64 && token.All(Uri.IsHexDigit))
            {
                return token.ToLowerInvariant();
            }
        }

        throw new AppUpdateException("The release checksum file does not contain a valid SHA-256 hash.");
    }

    private static void VerifySha256(string path, string expectedHash)
    {
        using FileStream stream = File.OpenRead(path);
        string actualHash = Convert.ToHexString(SHA256.HashData(stream));
        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppUpdateException(
                "The downloaded update failed SHA-256 verification and was not installed.");
        }
    }

    private static string FindStagedExecutable(string stagingRoot, Version releaseVersion)
    {
        foreach (string executable in Directory.EnumerateFiles(
                     stagingRoot,
                     "MeerkatEOS.exe",
                     SearchOption.AllDirectories))
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(executable);
            var fileVersion = new Version(
                info.FileMajorPart,
                info.FileMinorPart,
                info.FileBuildPart,
                info.FilePrivatePart);

            if (ReleaseVersion.Normalize(fileVersion) == ReleaseVersion.Normalize(releaseVersion))
            {
                return executable;
            }
        }

        throw new AppUpdateException(
            $"The update archive does not contain MeerkatEOS.exe for version {ReleaseVersion.Format(releaseVersion)}.");
    }

    private static bool AnyDifferentFile(string stagedDirectory, string targetDirectory)
    {
        if (!Directory.Exists(stagedDirectory))
        {
            return false;
        }

        foreach (string stagedFile in Directory.EnumerateFiles(
                     stagedDirectory,
                     "*",
                     SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(stagedDirectory, stagedFile);
            string targetFile = Path.Combine(targetDirectory, relative);
            if (!File.Exists(targetFile) || !FilesEqual(stagedFile, targetFile))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool FilesEqual(string first, string second)
    {
        var firstInfo = new FileInfo(first);
        var secondInfo = new FileInfo(second);
        if (!firstInfo.Exists || !secondInfo.Exists || firstInfo.Length != secondInfo.Length)
        {
            return false;
        }

        using FileStream firstStream = firstInfo.OpenRead();
        using FileStream secondStream = secondInfo.OpenRead();
        byte[] firstHash = SHA256.HashData(firstStream);
        byte[] secondHash = SHA256.HashData(secondStream);
        return firstHash.AsSpan().SequenceEqual(secondHash);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The ZIP/SHA files are disposable; the app can try again next time.
        }
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }

        [JsonPropertyName("assets")]
        public List<GitHubAsset>? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }
    }
}
