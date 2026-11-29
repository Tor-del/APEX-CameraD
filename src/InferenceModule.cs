namespace ApexCamera;

// Each module remembers its CPU fallback until it is disabled or the app restarts.
// Loading and execution failures are both covered; a CPU failure remains visible.
public sealed class InferenceModule<T> : IDisposable where T : IDisposable
{
    readonly Func<string, T> factory;
    readonly bool automatic;

    public T Value
    {
        get; private set;
    }
    public string Device { get; private set; } = "DirectML";
    public string? FallbackReason
    {
        get; private set;
    }

    public ModuleStatus Status => new("ready", Device, null, FallbackReason);

    public InferenceModule(Func<string, T> factory, string backend = "Auto")
    {
        this.factory = factory;
        automatic = backend == "Auto";
        Device = backend == "CPU" ? "CPU" : "DirectML";
        try
        {
            Value = factory(Device);
        }
        catch (Exception e) when (automatic)
        {
            Device = "CPU";
            FallbackReason = e.Message;
            Value = factory(Device);
        }
    }

    public void Run(Action<T> action)
    {
        try
        {
            action(Value);
        }
        catch (Exception e) when (automatic && Device == "DirectML")
        {
            Value.Dispose();
            Device = "CPU";
            FallbackReason = e.Message;
            Value = factory(Device);
            action(Value);
        }
    }

    public void Dispose() => Value.Dispose();
}
