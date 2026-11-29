using System.Collections.Concurrent;

namespace ApexCamera;

public sealed class GestureActivity
{
    public const double DurationMs = 1200;
    readonly ConcurrentDictionary<string, double> last = [];

    public void Record(string module, string gesture, double now) => last[module + ":" + gesture] = now;
    public double Remaining(string key, double now) => last.TryGetValue(key, out var fired) ? Math.Clamp(DurationMs - (now - fired), 0, DurationMs) : 0;
}
