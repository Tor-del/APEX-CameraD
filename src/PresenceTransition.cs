namespace ApexCamera;

public sealed record FrameTransition(OutputFrame From, EffectOptions Effect, float Progress);

public sealed record PresenceMix(float AwayAmount, float AssemblyProgress);

// Capture-time envelope. Both streams stay live; interrupted transitions continue from their current weight.
public sealed class PresenceTransition
{
    bool away, assembling;
    double started, assemblyStarted;
    float from, target;
    int duration;

    float Amount(double now) => duration <= 0 ? target : from + (target - from) * (float)Math.Clamp((now - started) / duration, 0, 1);

    public void Reset()
    {
        away = assembling = false;
        from = target = 0;
        duration = 0;
    }

    public PresenceMix Update(bool active, double now, ObsOptions options)
    {
        if (active != away)
        {
            from = Amount(now);
            target = active ? 1 : 0;
            started = now;
            duration = active ? options.AwayDuration : options.ReturnDuration;
            away = active;
            assembling = !active && options.ReturnAssembly?.Enabled == true;
            assemblyStarted = now + (!active && options.UsesEmptyCameraFrame ? duration : 0);
        }

        float progress = assembling && options.ReturnAssembly?.Enabled == true ? (float)Math.Clamp((now - assemblyStarted) / options.ReturnAssembly.Duration, 0, 1) : 1;
        if (progress >= 1)
            assembling = false;
        return new(Amount(now), progress);
    }
}
