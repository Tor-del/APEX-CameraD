using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

// Private recording helper: reads an explicit fixture, never enumerates or opens hardware.
sealed class GuideCaptureBackend(string fixture) : ICameraBackend
{
    public event Action<RawFrame>? Frame;

    public event Action<string>? Failed
    {
        add
        {
        }

        remove
        {
        }
    }

    public CameraMode? Actual
    {
        get; private set;
    }

    public bool Shared => false;

    readonly CancellationTokenSource stop = new();
    Task? worker;
    byte[] pixels = [];
    int width, height;
    string selected = "";

    void LoadFixture()
    {
        string path = fixture;
        if (Directory.Exists(fixture))
        {
            using var stream = new FileStream(Path.Combine(fixture, "current.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            path = reader.ReadToEnd().Trim();
        }

        if (path == selected)
            return;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(Path.GetFullPath(path));
        image.EndInit();
        var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        width = source.PixelWidth;
        height = source.PixelHeight;
        pixels = new byte[width * height * 4];
        source.CopyPixels(pixels, width * 4, 0);
        Actual = new(width, height, 30, "BGRA8");
        selected = path;
    }

    public Task<CameraMode[]> Open(string device)
    {
        LoadFixture();
        return Task.FromResult(new[] { Actual! });
    }

    public Task Start(CameraOptions options)
    {
        worker = Task.Run(async () =>
        {
            long number = 0;
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    LoadFixture();
                    Frame?.Invoke(new(++number, Clock.Ms, DateTimeOffset.UtcNow, width, height, pixels));
                    await Task.Delay(33, stop.Token);
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
        return Task.CompletedTask;
    }

    public async Task Stop()
    {
        stop.Cancel();
        if (worker != null)
            await worker;
    }

    public async ValueTask DisposeAsync()
    {
        await Stop();
        stop.Dispose();
    }

    public static CameraCapture Create(string fixture) => new(() =>
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!);
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(GuideCaptureBackend).Assembly.Location);
        info.ArgumentList.Add("--guide-capture-host");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        info.ArgumentList.Add(Path.GetFullPath(fixture));
        return info;
    });
}
