namespace ApexCamera;

// Advance a deadline instead of measuring from the last arrival. Otherwise a
// 30-FPS source arriving just under 33.33 ms repeatedly gets reduced to 15 FPS.
public sealed class FrameCadence
{
    double nextFrameMs;
    int currentFps;

    public void Reset()
    {
        nextFrameMs = 0;
        currentFps = 0;
    }

    public bool Take(double now, int fps)
    {
        if (fps <= 0)
        {
            Reset();
            return false;
        }

        double frameIntervalMs = 1000d / fps;
        if (currentFps != fps || nextFrameMs == 0)
        {
            currentFps = fps;
            nextFrameMs = now + frameIntervalMs;
            return true;
        }

        if (now + Math.Min(2, frameIntervalMs * .06) < nextFrameMs)
            return false;
        nextFrameMs = now - nextFrameMs > frameIntervalMs ? now + frameIntervalMs : nextFrameMs + frameIntervalMs;
        return true;
    }
}
