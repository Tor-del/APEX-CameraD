using System.Runtime.CompilerServices;

namespace ApexCamera;

// Keep brief recognition events distinct while coalescing each continuous stream.
public sealed class EventMailbox : IMessageChannel<byte[]>
{
    readonly object sync = new();
    readonly Queue<byte[]> events = new();
    readonly Dictionary<string, byte[]> latest = [];
    readonly SemaphoreSlim signal = new(0);
    bool signaled, complete;

    public void Put(byte[] data, string type = "status")
    {
        lock (sync)
        {
            if (complete)
                return;
            if (type is "recognition" or "gesture" or "presence")
            {
                if (events.Count == 64)
                    events.Dequeue();
                events.Enqueue(data);
            }
            else
                latest[type] = data;
            Wake();
        }
    }

    void Wake()
    {
        if (signaled)
            return;
        signaled = true;
        signal.Release();
    }

    public void Complete()
    {
        lock (sync)
        {
            complete = true;
            Wake();
        }
    }

    public async IAsyncEnumerable<byte[]> Read([EnumeratorCancellation] CancellationToken ct)
    {
        while (true)
        {
            await signal.WaitAsync(ct);
            while (true)
            {
                byte[]? next = null;
                bool finished;
                lock (sync)
                {
                    if (events.Count > 0)
                        next = events.Dequeue();
                    else if (latest.Count > 0)
                    {
                        var entry = latest.First();
                        next = entry.Value;
                        latest.Remove(entry.Key);
                    }

                    finished = complete && next == null;
                    if (next == null)
                        signaled = false;
                }

                if (finished)
                    yield break;
                if (next == null)
                    break;
                yield return next;
            }
        }
    }
}
