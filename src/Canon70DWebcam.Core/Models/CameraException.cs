namespace Canon70DWebcam.Core.Models;

/// <summary>An error returned by Canon's EDSDK, or a camera accessibility problem.</summary>
public sealed class CameraException : Exception
{
    public CameraException(string message, uint errorCode = 0, string? operation = null, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        Operation = operation;
    }

    public uint ErrorCode { get; }

    public string? Operation { get; }
}
