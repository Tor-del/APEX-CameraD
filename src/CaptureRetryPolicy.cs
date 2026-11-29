namespace ApexCamera;

public sealed class CaptureRetryPolicy
{
    readonly object syncRoot = new();
    readonly int[] retryDelaysMs;
    int attemptsTaken;
    double? retryAtMs;

    public CaptureRetryPolicy(params int[] delaysMs)
    {
        retryDelaysMs = delaysMs.Length == 0 ? [5000, 10000, 20000] : delaysMs;
    }

    public void Reset()
    {
        lock (syncRoot)
        {
            attemptsTaken = 0;
            retryAtMs = null;
        }
    }

    public void Failed(double now)
    {
        lock (syncRoot)
            retryAtMs = attemptsTaken < retryDelaysMs.Length ? now + retryDelaysMs[attemptsTaken] : null;
    }

    public bool Pending
    {
        get
        {
            lock (syncRoot)
                return retryAtMs != null;
        }
    }

    public int Seconds(double now)
    {
        lock (syncRoot)
            return retryAtMs is { } scheduledAtMs ? Math.Max(0, (int)Math.Ceiling((scheduledAtMs - now) / 1000)) : 0;
    }

    public bool Take(double now, bool wanted, bool demand)
    {
        lock (syncRoot)
        {
            if (!wanted || !demand || retryAtMs == null || now < retryAtMs)
                return false;
            attemptsTaken++;
            retryAtMs = null;
            return true;
        }
    }
}
