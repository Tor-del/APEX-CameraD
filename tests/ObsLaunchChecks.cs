using ApexCamera;

static class ObsLaunchChecks
{
    public static async Task Run()
    {
        int finds = 0, probes = 0;
        var expected = new ObsTarget
        {
            ProcessId = 123,
            ConfigRoot = "fixture"
        };
        var ready = await ObsLaunchMonitor.WaitForReady(
            _ => Task.FromResult(++finds < 3 ? null : expected),
            (_, _) => Task.FromResult(++probes >= 3),
            default,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromMilliseconds(1)
        );
        if (ready != expected || finds < 5 || probes != 3)
            throw new Exception("OBS readiness polling stopped before the process and scenes were ready");
        Console.WriteLine("PASS OBS launch monitoring waits for both the selected process and a usable scene list");
        bool timedOut = false;
        try
        {
            await ObsLaunchMonitor.WaitForReady(
                _ => Task.FromResult<ObsTarget?>(null),
                (_, _) => Task.FromResult(false),
                default,
                TimeSpan.FromMilliseconds(15),
                TimeSpan.FromMilliseconds(1)
            );
        }
        catch (TimeoutException)
        {
            timedOut = true;
        }

        if (!timedOut)
            throw new Exception("OBS readiness polling was not bounded");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool stopped = false;
        try
        {
            await ObsLaunchMonitor.WaitForReady(_ => Task.FromResult<ObsTarget?>(expected), (_, _) => Task.FromResult(true), canceled.Token);
        }
        catch (OperationCanceledException)
        {
            stopped = true;
        }

        if (!stopped)
            throw new Exception("Closing the launch dialog did not cancel readiness polling");
        Console.WriteLine("PASS OBS launch monitoring supports timeout and cancellation without starting another process");
    }
}
