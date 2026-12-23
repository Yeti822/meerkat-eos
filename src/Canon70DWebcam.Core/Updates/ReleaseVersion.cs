namespace Canon70DWebcam.Core.Updates;

/// <summary>Parses and compares version tags/releases without treating a missing build as a downgrade.</summary>
public static class ReleaseVersion
{
    public static Version Normalize(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return new Version(
            version.Major,
            version.Minor,
            Math.Max(0, version.Build),
            Math.Max(0, version.Revision));
    }

    public static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        string text = tag.Trim();
        if (text.Length > 1 && (text[0] == 'v' || text[0] == 'V'))
        {
            text = text[1..];
        }

        // Latest-release API should not return a prerelease, but strip any build metadata
        // or suffix rather than fail if a repository uses a v1.2.0-rc tag format.
        int suffix = text.IndexOfAny(['-', '+']);
        if (suffix >= 0)
        {
            text = text[..suffix];
        }

        if (!Version.TryParse(text, out Version? parsed))
        {
            return false;
        }

        version = Normalize(parsed);
        return true;
    }

    public static bool IsNewer(Version candidate, Version current) =>
        Normalize(candidate) > Normalize(current);

    public static string Format(Version version)
    {
        Version normalized = Normalize(version);
        return normalized.Revision > 0 ? normalized.ToString(4) : normalized.ToString(3);
    }
}
