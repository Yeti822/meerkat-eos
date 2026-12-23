using Canon70DWebcam.Core.Updates;

namespace Canon70DWebcam.Tests.Updates;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("v1.3.0", 1, 3, 0, 0)]
    [InlineData("1.3.0", 1, 3, 0, 0)]
    [InlineData("v1.3.0-rc.1", 1, 3, 0, 0)]
    [InlineData("v1.3.0+build.7", 1, 3, 0, 0)]
    public void TryParseTag_StripsPrefixSuffixAndNormalizes(string tag, int major, int minor, int build, int revision)
    {
        Assert.True(ReleaseVersion.TryParseTag(tag, out Version version));
        Assert.Equal(new Version(major, minor, build, revision), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("release")]
    [InlineData("v1")]
    public void TryParseTag_RejectsInvalidTags(string? tag)
    {
        Assert.False(ReleaseVersion.TryParseTag(tag, out _));
    }

    [Fact]
    public void IsNewer_ComparesThreePartTagWithFourPartAssemblyVersion()
    {
        Version current = new(1, 3, 0, 0);
        Version same = new(1, 3, 0);

        Assert.False(ReleaseVersion.IsNewer(same, current));
        Assert.True(ReleaseVersion.IsNewer(new Version(1, 3, 1), current));
        Assert.False(ReleaseVersion.IsNewer(new Version(1, 2, 9), current));
        Assert.True(ReleaseVersion.IsNewer(new Version(1, 3, 0, 1), current));
    }

    [Fact]
    public void Format_OmitsEmptyRevision()
    {
        Assert.Equal("1.3.0", ReleaseVersion.Format(new Version(1, 3)));
        Assert.Equal("1.3.0.4", ReleaseVersion.Format(new Version(1, 3, 0, 4)));
    }
}
