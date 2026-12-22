using System.IO.MemoryMappedFiles;
using Canon70DWebcam.Core.VirtualCamera;

namespace Canon70DWebcam.Tests.VirtualCamera;

public class UnityCaptureSenderTests
{
    [Fact]
    public async Task Sender_CreatesWantEvent_CompletesHandshake_AndWritesSharedMemory()
    {
        const int captureDevice = 23;
        string suffix = ((char)('0' + captureDevice)).ToString();
        string mutexName = "UnityCapture_Mutx" + suffix;
        string wantName = "UnityCapture_Want" + suffix;
        string sentName = "UnityCapture_Sent" + suffix;
        string dataName = "UnityCapture_Data" + suffix;

        using var mutex = new Mutex(false, mutexName);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        // Simulate the UnityCapture DirectShow filter (the receiver side of the protocol):
        // it owns the mutex and creates the Sent event and shared mapping only after the
        // sender has created the Want event.
        Task<ReceiverState> receiverTask = Task.Run(async () =>
        {
            EventWaitHandle? want = null;
            while (!EventWaitHandle.TryOpenExisting(wantName, out want))
            {
                await Task.Delay(10, cancellation.Token);
            }

            var sent = new EventWaitHandle(false, EventResetMode.AutoReset, sentName);
            MemoryMappedFile mapping = MemoryMappedFile.CreateOrOpen(dataName, 4096);
            MemoryMappedViewAccessor accessor = mapping.CreateViewAccessor(0, 4096);
            accessor.Write(0, 4096);

            want.Set();
            return new ReceiverState(want, sent, mapping, accessor);
        }, cancellation.Token);

        using var sender = new UnityCaptureSender(captureDevice);
        while (!sender.TryOpen())
        {
            cancellation.Token.ThrowIfCancellationRequested();
            await Task.Delay(10, cancellation.Token);
        }

        using ReceiverState receiver = await receiverTask;
        Assert.True(sender.IsOpen);

        // Two RGBA pixels in one row; enough to verify the header and payload copy.
        byte[] pixels =
        {
            1, 2, 3, 255,
            4, 5, 6, 255,
        };

        VirtualCameraSendResult result = sender.Send(pixels, width: 2, height: 1);
        Assert.Equal(VirtualCameraSendResult.Success, result);

        Assert.Equal(2, receiver.Accessor.ReadInt32(4));
        Assert.Equal(1, receiver.Accessor.ReadInt32(8));
        Assert.Equal(2, receiver.Accessor.ReadInt32(12)); // stride in pixels
        Assert.Equal(0, receiver.Accessor.ReadInt32(16)); // RGBA8
        Assert.Equal(0, receiver.Accessor.ReadInt32(20));
        Assert.Equal(0, receiver.Accessor.ReadInt32(24));
        Assert.Equal(1000, receiver.Accessor.ReadInt32(28));

        for (int i = 0; i < pixels.Length; i++)
        {
            Assert.Equal(pixels[i], receiver.Accessor.ReadByte(32 + i));
        }
    }

    private sealed class ReceiverState : IDisposable
    {
        public ReceiverState(
            EventWaitHandle want,
            EventWaitHandle sent,
            MemoryMappedFile mapping,
            MemoryMappedViewAccessor accessor)
        {
            Want = want;
            Sent = sent;
            Mapping = mapping;
            Accessor = accessor;
        }

        public EventWaitHandle Want { get; }

        public EventWaitHandle Sent { get; }

        public MemoryMappedFile Mapping { get; }

        public MemoryMappedViewAccessor Accessor { get; }

        public void Dispose()
        {
            Accessor.Dispose();
            Mapping.Dispose();
            Sent.Dispose();
            Want.Dispose();
        }
    }
}
