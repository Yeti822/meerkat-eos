namespace Canon70DWebcam.Core.Models;

/// <summary>Identity of the connected camera (or the built-in test pattern source).</summary>
public sealed record CameraInfo(
    string ProductName,
    string FirmwareVersion,
    string LensName,
    string PortName,
    bool IsMock)
{
    public static CameraInfo Unknown { get; } = new("Unknown camera", "Unknown", "Unknown", "Unknown", false);

    public bool IsEos70D =>
        !IsMock &&
        ProductName.Contains("EOS 70D", StringComparison.OrdinalIgnoreCase);

    public string DisplayName => IsMock ? "Test pattern" : ProductName;
}
