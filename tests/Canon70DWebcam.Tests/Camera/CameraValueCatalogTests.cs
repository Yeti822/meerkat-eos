using Canon70DWebcam.Core.Camera;

namespace Canon70DWebcam.Tests.Camera;

public class CameraValueCatalogTests
{
    [Theory]
    [InlineData(CameraValueKind.Aperture, 0x30u, "f/5.6")]
    [InlineData(CameraValueKind.ShutterSpeed, 0x70u, "1/125")]
    [InlineData(CameraValueKind.Iso, 0x48u, "ISO 100")]
    [InlineData(CameraValueKind.ExposureCompensation, 0x08u, "+1 EV")]
    [InlineData(CameraValueKind.WhiteBalance, 9u, "Color temperature")]
    [InlineData(CameraValueKind.PictureStyle, 0x81u, "Standard")]
    [InlineData(CameraValueKind.AfMode, 3u, "Manual Focus")]
    [InlineData(CameraValueKind.LiveViewAfMode, 1u, "Live AF (FlexiZone-Single)")]
    public void Label_ReturnsCanonEdSdkMeaning(CameraValueKind kind, uint value, string expected)
    {
        Assert.Equal(expected, CameraValueCatalog.Label(kind, value));
    }

    [Theory]
    [InlineData(20u, "Movie")]
    [InlineData(3u, "Manual")]
    [InlineData(null, "Unavailable")]
    public void AeModeLabel_MapsCommonModes(uint? mode, string expected)
    {
        Assert.Equal(expected, CameraValueCatalog.AeModeLabel(mode));
    }

    [Fact]
    public void BuildOptions_UsesCameraProvidedValues_SortsThem_AndSkipsInvalidSentinel()
    {
        uint[] available = [0x70, 0x68, 0xFFFFFFFF, 0xABC];

        IReadOnlyList<Canon70DWebcam.Core.Models.CameraOption> options =
            CameraValueCatalog.BuildOptions(CameraValueKind.ShutterSpeed, available, 0x70);

        Assert.Equal(3, options.Count);
        Assert.Equal(0x68u, options[0].Value);       // catalog order: 1/60 before 1/125
        Assert.Equal("1/60", options[0].Label);
        Assert.Equal(0x70u, options[1].Value);
        Assert.Equal(0xABCu, options[2].Value);
        Assert.StartsWith("Unknown (", options[2].Label);
    }

    [Fact]
    public void BuildOptions_AddsCurrentValueWhenTheCameraDidNotListIt()
    {
        IReadOnlyList<Canon70DWebcam.Core.Models.CameraOption> options =
            CameraValueCatalog.BuildOptions(CameraValueKind.Aperture, new[] { 0x08u }, currentValue: 0x30u);

        Assert.Equal(2, options.Count);
        Assert.Equal(0x30u, options[0].Value);
        Assert.Equal("f/5.6", options[0].Label);
        Assert.Equal(0x08u, options[1].Value);
    }

    [Fact]
    public void BuildOptions_ReturnsEmptyWhenCameraAllowsNothingAndThereIsNoCurrentValue()
    {
        IReadOnlyList<Canon70DWebcam.Core.Models.CameraOption> options =
            CameraValueCatalog.BuildOptions(CameraValueKind.Iso, Array.Empty<uint>(), currentValue: null);

        Assert.Empty(options);
    }

    [Fact]
    public void ColorTemperatureOptions_CoverThe70DRange()
    {
        IReadOnlyList<Canon70DWebcam.Core.Models.CameraOption> options =
            CameraValueCatalog.BuildOptions(CameraValueKind.ColorTemperature, null, 5200);

        Assert.Equal(76, options.Count);
        Assert.Equal(2500u, options[0].Value);
        Assert.Equal(10000u, options[^1].Value);
        Assert.Contains(options, o => o.Value == 5200 && o.Label == "5200 K");
    }
}
