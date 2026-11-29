namespace ApexCamera;

public static class CaptureReconfiguration
{
    public static async Task Run(bool resume, Func<Task> stop, Func<Task> update, Func<Task> start)
    {
        if (resume)
            await stop();
        await update();
        if (resume)
            await start();
    }
}
