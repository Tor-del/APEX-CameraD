namespace ApexCamera;

public static class ObsLaunchMonitor
{
    public static async Task<ObsTarget> WaitForReady(
        Func<CancellationToken, Task<ObsTarget?>> find,
        Func<ObsTarget, CancellationToken, Task<bool>> ready,
        CancellationToken token,
        TimeSpan? timeout = null,
        TimeSpan? interval = null
    )
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(timeout ?? TimeSpan.FromSeconds(60));
        try
        {
            while (true)
            {
                limit.Token.ThrowIfCancellationRequested();
                var target = await find(limit.Token);
                if (target != null && await ready(target, limit.Token))
                    return target;
                await Task.Delay(interval ?? TimeSpan.FromMilliseconds(500), limit.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("OBS did not become ready in time. Keep OBS open and try waiting again.");
        }
    }

    public static async Task<bool> Ready(ObsTarget target, CancellationToken token)
    {
        var credentials = ObsDiscovery.ReadCredentials(target.ConfigRoot);
        int port = target.PortOverride ?? credentials?.Port ?? 4455;
        if (target.ProcessId is not { } pid || ObsDiscovery.OwnsPort(pid, port) != true)
            return false;
        using var client = new ObsConnection();
        using var cancellation = token.Register(client.Cancel);
        try
        {
            await client.Connect(port, target.PasswordOverride ?? credentials?.Password ?? "");
            await client.Request("GetSceneList", new
            {
            });
            return true;
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            return false;
        }
    }
}
