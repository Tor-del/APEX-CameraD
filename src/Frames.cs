using System.Diagnostics;
using System.Threading.Channels;

namespace ApexCamera;

// Immutable arrays are owned by the frame. Consumers may retain it; no pooled buffer is reused.
public sealed record RawFrame(long Number, double CapturedMs, DateTimeOffset CapturedUtc, int Width, int Height, byte[] Bgra)
{
    public SourceCropOptions? SourceCrop
    {
        get; init;
    }
    public bool HasSourcePadding
    {
        get; init;
    }
}

public sealed record OutputFrame(long Number, double CapturedMs, int Width, int Height, byte[] Bgra);

public sealed record MaskFrame(long Number, double CapturedMs, int Width, int Height, float[] Values)
{
    // Retain only the exact inference input for optional clean-plate verification.
    // Never expose camera pixels when a mask is serialized through the API.
    [System.Text.Json.Serialization.JsonIgnore]
    public RawFrame? SourceFrame { get; init; }

    // Snapshot protection uses unsmoothed evidence to notice entry before the
    // normal temporally smoothed presence detector has switched to present.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool? SourceHasForeground { get; init; }
}

public interface IVideoOutput
{
    void Publish(OutputFrame frame);
}

public static class Clock
{
    public static double Ms => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
}

public interface IMessageChannel<T>
{
    IAsyncEnumerable<T> Read(CancellationToken ct);
    void Complete();
}

public sealed class LatestChannel<T> : IMessageChannel<T>
{
    readonly Channel<T> channel = Channel.CreateBounded<T>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = false });

    public void Put(T value) => channel.Writer.TryWrite(value);
    public IAsyncEnumerable<T> Read(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
    public void Complete() => channel.Writer.TryComplete();
}
