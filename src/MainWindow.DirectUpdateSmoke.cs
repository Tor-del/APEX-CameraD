using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed partial class MainWindow
{
    internal void LoadUpdateSmokeProfile()
    {
        if (!smokeMode) throw new InvalidOperationException("Requires isolated smoke profile.");
        var saved = store.Load();
        pipeline.Update(saved with { Camera = pipeline.Settings.Camera });
    }

    sealed class UpdateSmokeTransport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) => send(request, cancellation);
    }

    public async Task DirectUpdateUiSmoke(string output)
    {
        if (!smokeMode) throw new InvalidOperationException("Requires isolated smoke profile.");
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement element) yield return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i))) yield return child;
        }
        void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
            File.AppendAllText(output + ".txt", "PASS " + message + Environment.NewLine);
        }
        async Task Wait(Func<bool> condition)
        {
            for (int i = 0; !condition() && i < 200; i++) await Task.Delay(25);
            Check(condition(), "UI operation completed within timeout");
        }
        async Task Capture(Window dialog, string suffix)
        {
            await Task.Delay(100);
            dialog.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(dialog);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(output + "." + suffix + ".png");
            encoder.Save(file);
        }
        var update = new ReleaseUpdate("v9.9.9", "9.9.9", AppInfo.Repository + "/releases/download/v9.9.9/APEX-CameraD-Setup-9.9.9-x64.exe", AppInfo.Repository + "/releases/tag/v9.9.9", AppInfo.Repository + "/releases/download/v9.9.9/APEX-CameraD-9.9.9-SHA256SUMS.txt");
        int requests = 0;
        string mode = "wait";
        using var transport = new HttpClient(new UpdateSmokeTransport(async (request, token) =>
        {
            requests++;
            if (mode == "offline") throw new HttpRequestException("Synthetic network failure.");
            if (request.RequestUri!.AbsolutePath.EndsWith(".txt"))
                return new(HttpStatusCode.OK) { Content = new StringContent(Convert.ToHexString(SHA256.HashData(new byte[] { 42 })) + "  APEX-CameraD-Setup-9.9.9-x64.exe") };
            if (mode == "wait") await Task.Delay(Timeout.Infinite, token);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent([0]) };
        }));
        createUpdateClient = () => new DirectUpdates(transport);
        findLatestUpdate = _ => Task.FromResult<ReleaseUpdate?>(update);
        double? stableHeight = null;
        try
        {
            foreach (string language in new[] { "ru", "en" })
            {
                pipeline.Update(pipeline.Settings with { Ui = pipeline.Settings.Ui with { Language = language } });
                var dialog = UpdateDialog(update);
                dialog.Show();
                dialog.UpdateLayout();
                var buttons = Elements(dialog).OfType<Button>().Where(b => b.Name.Length > 0).ToDictionary(b => b.Name);
                var download = buttons["DownloadUpdate"];
                Check(download.IsDefault == BuildFeatures.EnableDirectUpdates, "Enter routes to primary action only in direct builds");
                Check(download.Visibility == (BuildFeatures.EnableDirectUpdates ? Visibility.Visible : Visibility.Collapsed) && buttons["ManualDownloadUpdate"].Visibility == download.Visibility, "feature flag controls both download buttons");
                Check(stableHeight == null || Math.Abs(dialog.ActualHeight - stableHeight.Value) < .5, "language change preserves dialog size");
                stableHeight = dialog.ActualHeight;
                await Capture(dialog, language + "-idle");
                if (BuildFeatures.EnableDirectUpdates)
                {
                    mode = "wait";
                    download.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Wait(() => requests > 0 && !download.IsEnabled);
                    int before = requests;
                    download.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(100);
                    Check(requests == before && !buttons["ManualDownloadUpdate"].IsEnabled, "repeat click and manual download blocked during operation");
                    await Capture(dialog, language + "-downloading");
                    buttons["CancelUpdate"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Wait(() => download.IsEnabled);
                    Check(!closing && IsVisible, "cancel leaves app running");
                    foreach (var failure in new[] { "offline", "corrupt" })
                    {
                        mode = failure;
                        download.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Wait(() => download.IsEnabled);
                        await Capture(dialog, language + "-" + failure);
                        Check(!closing && buttons["ManualDownloadUpdate"].IsEnabled && Math.Abs(dialog.ActualHeight - stableHeight.Value) < .5, failure + " preserves layout, retry and manual action");
                    }
                }
                else
                {
                    download.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    buttons["ManualDownloadUpdate"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(requests == 0, "disabled UI handlers cannot start download");
                }
                dialog.Close();
            }
        }
        finally
        {
            createUpdateClient = () => new();
            findLatestUpdate = cancellation => new ReleaseUpdates().Check(AppInfo.Version, cancellation);
        }
    }
}
