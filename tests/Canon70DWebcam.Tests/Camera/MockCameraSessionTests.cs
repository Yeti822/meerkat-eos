using Canon70DWebcam.Core.Camera;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Tests.Camera;

public class MockCameraSessionTests
{
    [Fact]
    public async Task Connect_And_Settings_AreUsableWithoutHardware()
    {
        await using var camera = new MockCameraSession();

        CameraInfo info = await camera.ConnectAsync();
        Assert.True(info.IsMock);
        Assert.Contains("simulated", info.ProductName, StringComparison.OrdinalIgnoreCase);
        Assert.True(camera.IsConnected);

        CameraSnapshot initial = await camera.ReadSnapshotAsync();
        Assert.Equal(0x30u, initial.Aperture);
        Assert.Equal(0x70u, initial.ShutterSpeed);
        Assert.Equal(0x48u, initial.Iso);
        Assert.Contains(initial.ApertureOptions, o => o.Value == 0x30 && o.Label == "f/5.6");

        await camera.SetValueAsync(CameraSetting.Iso, 0x60);
        await camera.SetValueAsync(CameraSetting.Aperture, 0x20);
        await camera.SetValueAsync(CameraSetting.ColorTemperature, 5600);

        CameraSnapshot updated = await camera.ReadSnapshotAsync(includeOptions: false);
        Assert.Equal(0x60u, updated.Iso);
        Assert.Equal(0x20u, updated.Aperture);
        Assert.Equal(5600u, updated.ColorTemperature);
        Assert.Equal(9u, updated.WhiteBalance);

        await camera.DisconnectAsync();
        Assert.False(camera.IsConnected);
    }

    [Fact]
    public async Task LiveView_EmitsFrames()
    {
        await using var camera = new MockCameraSession();
        await camera.ConnectAsync();

        var firstFrame = new TaskCompletionSource<VideoFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        camera.FrameArrived += (_, frame) => firstFrame.TrySetResult(frame);

        await camera.StartLiveViewAsync();
        Assert.True(camera.IsLiveViewRunning);

        Task completed = await Task.WhenAny(firstFrame.Task, Task.Delay(TimeSpan.FromSeconds(4)));
        Assert.Same(firstFrame.Task, completed);

        VideoFrame frame = await firstFrame.Task;
        Assert.Equal(1024, frame.Width);
        Assert.Equal(680, frame.Height);
        Assert.Equal(1024 * 680 * 4, frame.Pixels.Length);
        Assert.True(frame.Sequence > 0);

        await camera.StopLiveViewAsync();
        Assert.False(camera.IsLiveViewRunning);
    }
}
