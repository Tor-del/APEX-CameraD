using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace ApexCamera;

// Same-user IPC only; no frames are written to disk. Keep only the latest frame.
public sealed class CaptureFrameChannel : IDisposable
{
    public const int MaxPixels = 4096 * 4096;
    const int Header = 1024;
    const long Capacity = Header + MaxPixels * 4L;
    readonly MemoryMappedFile mapping;
    readonly MemoryMappedViewAccessor view;
    readonly Mutex mutex;
    readonly EventWaitHandle ready;
    long sequence, lastSequence;
    bool disposed;

    public CaptureFrameChannel(string token, bool create)
    {
        if (token.Length != 64 || token.Any(c => !Uri.IsHexDigit(c)))
            throw new ArgumentException("Invalid capture channel");
        var name = @"Local\APEXCameraD.Capture." + token;
        mapping = create ? MemoryMappedFile.CreateNew(name, Capacity) : MemoryMappedFile.OpenExisting(name);
        view = mapping.CreateViewAccessor();
        mutex = new Mutex(false, name + ".Lock");
        ready = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Ready");
    }

    bool Enter(int wait = 0)
    {
        try
        {
            return mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    public void Write(RawFrame frame)
    {
        if (frame.Width < 1 || frame.Height < 1 || frame.Width > 8192 || frame.Height > 8192 || (long)frame.Width * frame.Height > MaxPixels || frame.Bgra.LongLength != (long)frame.Width * frame.Height * 4)
        {
            Fail("Unsupported camera frame size");
            return;
        }

        if (!Enter())
            return;
        try
        {
            view.Write(16, frame.Width);
            view.Write(20, frame.Height);
            view.Write(24, frame.CapturedMs);
            view.Write(32, frame.CapturedUtc.UtcTicks);
            view.WriteArray(Header, frame.Bgra, 0, frame.Bgra.Length);
            view.Write(8, ++sequence);
        }
        finally
        {
            mutex.ReleaseMutex();
        }

        ready.Set();
    }

    public void Fail(string error)
    {
        var bytes = Encoding.UTF8.GetBytes(error);
        if (!Enter(100))
            return;
        try
        {
            int length = Math.Min(bytes.Length, 768);
            view.WriteArray(64, bytes, 0, length);
            view.Write(40, length);
        }
        finally
        {
            mutex.ReleaseMutex();
        }

        ready.Set();
    }

    public (RawFrame? Frame, string? Error) Read()
    {
        if (!Enter())
            return (null, null);
        try
        {
            int count = view.ReadInt32(40);
            if (count is > 0 and <= 768)
            {
                var bytes = new byte[count];
                view.ReadArray(64, bytes, 0, count);
                return (null, Encoding.UTF8.GetString(bytes));
            }

            long current = view.ReadInt64(8);
            if (current == 0 || current == lastSequence)
                return (null, null);
            int w = view.ReadInt32(16), h = view.ReadInt32(20);
            if (w < 1 || h < 1 || w > 8192 || h > 8192 || (long)w * h > MaxPixels)
                throw new InvalidDataException("Invalid capture dimensions");
            var pixels = new byte[w * h * 4];
            view.ReadArray(Header, pixels, 0, pixels.Length);
            lastSequence = current;
            return (new(current, view.ReadDouble(24), new DateTimeOffset(view.ReadInt64(32), TimeSpan.Zero), w, h, pixels), null);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public void ClearFailure()
    {
        if (!Enter())
            return;
        try
        {
            view.Write(40, 0);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public bool Wait() => ready.WaitOne(100);

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        view.Dispose();
        mapping.Dispose();
        mutex.Dispose();
        ready.Dispose();
    }
}
