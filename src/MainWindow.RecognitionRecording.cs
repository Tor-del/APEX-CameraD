using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    public async Task RecordRecognition(string directory, string fixtures)
    {
        recordingGuide = true;
        timer.Stop();
        Width = 1120;
        Height = 1000;
        var root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        var sequence = Path.GetFullPath(fixtures);
        int number = 0;
        string caption = "", eventText = "Waiting for a recognition event…";
        int eventCount = 0;
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement e)
                yield return e;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        async Task Frames(int count, FrameworkElement? target = null)
        {
            for (int i = 0; i < count; i++)
            {
                await Task.Delay(100);
                await Dispatcher.Yield(DispatcherPriority.Render);
                UpdateStatus();
                UpdateLayout();
                var screen = new DrawingVisual();
                using (var dc = screen.RenderOpen())
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(19, 22, 28)), null, new Rect(0, 0, 1840, 1040));
                    void Draw(FrameworkElement element, Rect bounds)
                    {
                        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(element);
                        dc.DrawImage(bitmap, bounds);
                    }

                    Draw(this, new Rect(0, 0, ActualWidth, ActualHeight));
                    void Text(string value, double x, double y, double size, double width, Brush? brush = null)
                    {
                        var label = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush ?? Brushes.WhiteSmoke, 1)
                        {
                            MaxTextWidth = width
                        };
                        dc.DrawText(label, new Point(x, y));
                    }

                    Text("APEX CameraD · Local recognition", 1140, 16, 26, 680);
                    Text(caption, 1140, 64, 20, 680, Brushes.LightSkyBlue);
                    if (previewWindow is { ActualWidth: > 0 })
                        Draw(previewWindow, new Rect(1140, 135, 680, 570));
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(30, 34, 42)), new Pen(Brushes.DimGray, 1), new Rect(1140, 724, 680, 260), 8, 8);
                    Text("Live WebSocket event · approved read-only client", 1157, 740, 18, 645, Brushes.LightSkyBlue);
                    Text(eventText, 1157, 778, 17, 645);
                    Text("Public test images · real models and API · no physical camera", 1140, 1001, 15, 680, Brushes.LightGray);
                    var consent = OwnedWindows.OfType<Window>().FirstOrDefault(w => w != previewWindow && w.Title.Contains("access request"));
                    if (consent is { ActualWidth: > 0 })
                        Draw(consent, new Rect(300, 100, consent.ActualWidth, consent.ActualHeight));
                    if (target != null && target.IsVisible)
                    {
                        var p = target.TranslatePoint(new Point(target.ActualWidth / 2, target.ActualHeight / 2), this);
                        dc.DrawEllipse(null, new Pen(Brushes.DeepSkyBlue, 4), p, 24, 24);
                    }
                }

                var frame = new RenderTargetBitmap(1840, 1040, 96, 96, PixelFormats.Pbgra32);
                frame.Render(screen);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame));
                using var file = File.Create(Path.Combine(root, $"{number++:D4}.png"));
                encoder.Save(file);
            }
        }

        void SelectFixture(string file)
        {
            string pointer = Path.Combine(sequence, "current.txt");
            File.WriteAllText(pointer + ".tmp", Path.Combine(sequence, file));
            File.Move(pointer + ".tmp", pointer, true);
            pipeline.Tracking.Clear();
        }

        async Task Until(Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); i++)
                await Task.Delay(100);
            if (!condition())
                throw new InvalidOperationException("Recognition recording did not obtain real model results: " + caption);
        }

        void Section(string id)
        {
            page = id;
            BuildPage();
            pageScroll!.ScrollToHome();
        }

        pipeline.Update(new()
        {
            Camera = new("demo", 512, 512, 30, "BGRA8"),
            Ui = new(Theme: "dark", Language: "en", ShowSkeleton: true, ShowFaceLandmarks: true, ShowHandLandmarks: true)
        });
        page = "api";
        BuildShell();
        await RetryCapture();
        ToggleDetached();
        previewWindow!.Width = 680;
        previewWindow.Height = 570;
        previewWindow.UpdateLayout();
        caption = "An integration requests access; the user approves it.";
        using var http = new HttpClient
        {
            BaseAddress = new Uri(server.Origin)
        };
        var request = await http.PostAsJsonAsync("/api/v1/access/requests", new
        {
            appName = "Recognition video demo",
            scope = "read"
        });
        request.EnsureSuccessStatusCode();
        var challenge = await request.Content.ReadFromJsonAsync<AccessChallenge>(JsonData.Options) ?? throw new InvalidDataException();
        await Until(() => OwnedWindows.OfType<Window>().Any(w => w.Title.Contains("access request")));
        await Frames(15);
        var prompt = OwnedWindows.OfType<Window>().Single(w => w.Title.Contains("access request"));
        ((Button)Elements(prompt).Single(e => e is Button b && b.Content as string == "Allow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AccessPoll? permission = null;
        for (int i = 0; i < 20 && permission?.State != "approved"; i++)
        {
            await Task.Delay(1100);
            var response = await http.PostAsJsonAsync("/api/v1/access/token", new
            {
                requestId = challenge.RequestId,
                requestSecret = challenge.RequestSecret
            });
            permission = await response.Content.ReadFromJsonAsync<AccessPoll>(JsonData.Options);
        }

        if (permission?.AccessToken == null)
            throw new InvalidOperationException("Recording integration was not approved");
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/api/v1/events?token={permission.AccessToken}&types=recognition"), default);
        using var readerStop = new CancellationTokenSource();
        var reading = Task.Run(async () =>
        {
            try
            {
                var buffer = new byte[32768];
                while (!readerStop.IsCancellationRequested)
                {
                    using var message = new MemoryStream();
                    WebSocketReceiveResult part;
                    do
                    {
                        part = await socket.ReceiveAsync(buffer, readerStop.Token);
                        if (part.MessageType == WebSocketMessageType.Close)
                            return;
                        message.Write(buffer, 0, part.Count);
                    }
                    while (!part.EndOfMessage);
                    using var json = JsonDocument.Parse(message.ToArray());
                    var data = json.RootElement;
                    if (data.TryGetProperty("type", out var type) && type.GetString() == "recognition")
                    {
                        eventText = JsonSerializer.Serialize(
                                new
                                {
                                    type = "recognition",
                                    name = data.GetProperty("name").GetString(),
                                    gesture = data.GetProperty("gesture").GetString(),
                                    matchedSides = data.GetProperty("matchedSides"),
                                    score = data.GetProperty("score").GetSingle()
                                },
                                new JsonSerializerOptions { WriteIndented = true }
                            );
                        Interlocked.Increment(ref eventCount);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (WebSocketException) when (readerStop.IsCancellationRequested)
            {
            }
        });
        try
        {
            caption = "Face · 478 landmarks: eyes, lips, nose and face outline";
            Section("face");
            var enable = Elements(body).OfType<CheckBox>().First();
            await Frames(6, enable);
            enable.IsChecked = true;
            SelectFixture("face.png");
            await Until(() => pipeline.Tracking.LatestFace is { State: "present", Landmarks.Length: 478 });
            await Frames(25, enable);
            var advanced = (Expander)Elements(body).Single(e => e.Name == "RecognitionAdvanced");
            advanced.IsExpanded = true;
            await Frames(18, advanced);
            advanced.IsExpanded = false;
            pipeline.Update(pipeline.Settings with
            {
                Models = pipeline.Settings.Models with
                {
                    Face = false
                }
            });
            Section("hands");
            enable = Elements(body).OfType<CheckBox>().First();
            await Frames(6, enable);
            enable.IsChecked = true;
            foreach (var (file, gesture, label) in new[] {
                ("thumb_up.jpg", "thumbs_up", "Thumbs up"),
                ("right_hands.jpg", "open_palm", "Open palm"),
                ("fist.jpg", "fist", "Fist"),
                ("victory.jpg", "victory", "Victory / V")
            }

            )
            {
                caption = "Hands · " + label + " · 21 landmarks per hand";
                SelectFixture(file);
                await Until(() => pipeline.Tracking.LatestHands?.Hands.Any(h => h.Gesture == gesture) == true);
                await Frames(22);
            }

            var header = Elements(body).OfType<Button>().First(b => b.Name == "GestureHeader");
            header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            caption = "Named gesture rules · threshold, hold time and cooldown";
            await Frames(18, header);
            pipeline.Update(pipeline.Settings with
            {
                Models = pipeline.Settings.Models with
                {
                    Hands = false
                }
            });
            caption = "Body · 17 landmarks; upper-body tracking without visible legs";
            Section("pose");
            SelectFixture("upper-body.png");
            enable = Elements(body).OfType<CheckBox>().First();
            enable.IsChecked = true;
            await Until(() => pipeline.Tracking.Latest is { State: "present", Points.Length: 17 });
            await Frames(25, enable);
            caption = "REST + WebSocket API · subscribe to gestures and landmarks";
            Section("api");
            await Frames(22);
            if (eventCount < 1)
                throw new InvalidOperationException("No real WebSocket recognition event was recorded");
        }
        finally
        {
            readerStop.Cancel();
            socket.Abort();
            await reading;
            server.Access.Revoke(permission.ClientId!);
            previewWindow?.Close();
            await pipeline.Stop();
        }

        File.WriteAllText(
            root + ".complete.txt",
            $"PASS: actual 478-point face, four hand gestures, 17-point upper-body pose and {eventCount} authenticated WebSocket recognition events; no physical camera or credentials in frames."
        );
    }
}
