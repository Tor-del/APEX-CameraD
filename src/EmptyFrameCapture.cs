namespace ApexCamera;

/// <summary>Rate-limited, delayed publication of empty-scene snapshots.</summary>
public sealed class EmptyFrameCapture
{
    public const int ConfirmationMs = 1000;
    const float ForegroundConfidence = .6f;
    static readonly Settings maskOnlySettings = new();
    MaskFrame? candidate;
    double? lastSaved;
    double lastObserved = double.NegativeInfinity, lastCurrent = double.NegativeInfinity;
    long lastNumber = -1;
    int interval;

    public void Reset()
    {
        candidate = null;
        lastSaved = null;
        lastObserved = lastCurrent = double.NegativeInfinity;
        lastNumber = -1;
        interval = 0;
    }

    public MaskFrame? Update(MaskFrame? mask, RawFrame current, bool? present, int intervalMs)
    {
        if (current.CapturedMs < lastCurrent) Reset();
        lastCurrent = current.CapturedMs;
        intervalMs = Math.Clamp(intervalMs, 1000, 60000);
        if (interval != intervalMs) { candidate = null; interval = intervalMs; }
        if (present != false || mask?.SourceFrame is not { } frame ||
            frame.Number != mask.Number || frame.CapturedMs != mask.CapturedMs ||
            frame.Number > current.Number || frame.CapturedMs > current.CapturedMs ||
            current.CapturedMs - frame.CapturedMs > ConfirmationMs ||
            frame.Width != current.Width || frame.Height != current.Height || frame.SourceCrop != current.SourceCrop ||
            mask.Width <= 0 || mask.Height <= 0 || (long)mask.Width * mask.Height != mask.Values.Length ||
            !mask.Values.All(float.IsFinite))
        {
            candidate = null;
            return null;
        }
        // Re-reading one result must never confirm its own snapshot.
        if (mask.Number <= lastNumber || mask.CapturedMs <= lastObserved) return null;
        if (mask.CapturedMs - lastObserved > ConfirmationMs) candidate = null;
        lastNumber = mask.Number;
        lastObserved = mask.CapturedMs;
        if ((mask.SourceHasForeground ?? HasForeground(mask.Values, mask.Width, mask.Height)) ||
            VideoPipeline.DetectPresence(frame, maskOnlySettings, mask, null, null, null) != false)
        {
            candidate = null;
            return null;
        }
        MaskFrame? approved = null;
        if (candidate?.SourceFrame is { } pending &&
            (pending.Width != current.Width || pending.Height != current.Height || pending.SourceCrop != current.SourceCrop))
            candidate = null;
        if (candidate != null && mask.CapturedMs - candidate.CapturedMs >= ConfirmationMs)
        {
            approved = candidate;
            lastSaved = candidate.CapturedMs;
            candidate = null;
        }
        if (candidate == null && (lastSaved == null || mask.CapturedMs - lastSaved >= intervalMs))
            candidate = mask;
        return approved;
    }

    // Reject coherent small foreground regions before they reach the normal 2%
    // presence threshold, while tolerating isolated segmentation noise.
    public static bool HasForeground(float[] values, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height != values.Length) return true;
        int count = 0;
        foreach (float value in values)
        {
            if (!float.IsFinite(value)) return true;
            if (value >= ForegroundConfidence) count++;
        }
        int clusterLimit = Math.Min(values.Length, Math.Max(4, (int)Math.Ceiling(values.Length * .0002)));
        int totalLimit = Math.Min(values.Length, Math.Max(4, (int)Math.Ceiling(values.Length * .002)));
        if (count >= totalLimit) return true;
        if (count < clusterLimit) return false;
        var visited = new bool[values.Length];
        var queue = new int[clusterLimit];
        for (int i = 0; i < values.Length; i++)
        {
            if (visited[i] || values[i] < ForegroundConfidence) continue;
            int head = 0, tail = 1;
            queue[0] = i;
            visited[i] = true;
            while (head < tail)
            {
                int pixel = queue[head++], x = pixel % width, y = pixel / width;
                for (int direction = 0; direction < 4; direction++)
                {
                    if (direction == 0 && x == 0 || direction == 1 && x == width - 1 ||
                        direction == 2 && y == 0 || direction == 3 && y == height - 1) continue;
                    int next = direction switch { 0 => pixel - 1, 1 => pixel + 1, 2 => pixel - width, _ => pixel + width };
                    if (visited[next] || values[next] < ForegroundConfidence) continue;
                    visited[next] = true;
                    if (tail + 1 >= clusterLimit) return true;
                    queue[tail++] = next;
                }
            }
        }
        return false;
    }
}
