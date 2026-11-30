using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task MediaSmoke(string imagePath, string? faceFixture, Func<FrameworkElement, string, Task> capture)
    {
        var original = pipeline.Settings;
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement element)
                yield return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        try
        {
            foreach (var module in new[] {
                "face",
                "hands",
                "pose"
            }

            )
            {
                page = module;
                BuildPage();
                UpdateLayout();
                var before = pipeline.Settings.Attachments.Length;
                ((Button)Elements(body).Single(e => e.Name == "AddAttachment")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                UpdateLayout();
                if (pipeline.Settings.Attachments.Length != before + 1)
                    throw new InvalidOperationException("Attachment was not added");
                var card = Elements(body).OfType<Border>().Last(e => e.Name == "AttachmentCard");
                card.BringIntoView();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await capture(this, "attachment-settings-" + module);
                ((Button)Elements(card).Single(e => e.Name == "AttachmentEye")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (pipeline.Settings.Attachments.Last().Enabled)
                    throw new InvalidOperationException("Attachment eye did not disable media");
                ((Button)Elements(card).Single(e => e.Name == "RemoveAttachment")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (pipeline.Settings.Attachments.Length != before)
                    throw new InvalidOperationException("Attachment was not removed");
            }

            foreach (var mode in new[] {
                "disabled",
                "camera",
                "last_empty_frame",
                "transparent",
                "color",
                "image",
                "video"
            }

            )
            {
                pipeline.Update(original with
                {
                    Obs = new(AwayEnabled: mode != "disabled", AwayMode: mode == "disabled" ? "transparent" : mode)
                });
                page = "presence";
                BuildPage();
                UpdateLayout();
                var names = Elements(body).Select(e => e.Name).ToHashSet();
                if (names.Contains("ObsOpacity") || names.Contains("ObsAwayColor") != (mode == "color") || names.Contains("ObsAwayMedia") != (mode is "image" or "video"))
                    throw new InvalidOperationException("Presence controls do not match the mode");
                pageScroll!.ScrollToEnd();
                await capture(this, "presence-mode-" + mode);
            }

            if (faceFixture == null)
                return;
            var photo = new BitmapImage(new Uri(Path.GetFullPath(faceFixture)));
            var formatted = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[formatted.PixelWidth * formatted.PixelHeight * 4];
            formatted.CopyPixels(pixels, formatted.PixelWidth * 4, 0);
            var input = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, formatted.PixelWidth, formatted.PixelHeight, pixels);
            using var tracker = new FaceInference(id => new Microsoft.ML.OnnxRuntime.InferenceSession(TrackingEngine.ModelPath(id)));
            var face = tracker.Process(input, "overlay-fixture", new()
            {
                Models = new(Face: true)
            });
            var red = new byte[32 * 32 * 4];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    if ((x - 15.5) * (x - 15.5) + (y - 15.5) * (y - 15.5) < 210)
                    {
                        red[(y * 32 + x) * 4 + 2] = 255;
                        red[(y * 32 + x) * 4 + 3] = 255;
                    }

            var mediaFile = Path.ChangeExtension(imagePath, "attachment-fixture.png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32, 32, 96, 96, PixelFormats.Bgra32, null, red, 128)));
            using (var file = File.Create(mediaFile))
                encoder.Save(file);
            var attachment = new MediaAttachment
            {
                Module = "face",
                Anchor = "nose_tip",
                Media = Path.GetFullPath(mediaFile),
                Scale = .22f
            };
            var config = new Settings
            {
                Models = new(Face: true),
                Attachments = [attachment]
            };
            var media = new AttachmentMedia();
            var sprite = media.Get(attachment)!;
            var anchors = AttachmentGeometry.Resolve(attachment, input, config, face, null, null);
            if (anchors.Length != 1)
                throw new InvalidOperationException("No nose anchor in public fixture");
            using var renderer = new GpuRenderer();
            var result = renderer.Render(input, null, config, anchors.Select(anchor => AttachmentGeometry.Place(attachment, anchor, sprite, input, config.Image)).ToArray());
            BitmapSource Bitmap(OutputFrame output)
            {
                var bitmap = BitmapSource.Create(output.Width, output.Height, 96, 96, PixelFormats.Bgra32, null, output.Bgra, output.Width * 4);
                bitmap.Freeze();
                return bitmap;
            }

            var view = new PreviewSurface
            {
                Width = 640,
                Height = 640,
                Frame = Bitmap(result),
                Options = new()
                {
                    Ui = new(ShowFaceLandmarks: false)
                }
            };
            view.Measure(new Size(640, 640));
            view.Arrange(new Rect(0, 0, 640, 640));
            await capture(view, "overlay-nose");
            var videoFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(faceFixture))!, "attachment-test.mp4");
            if (!File.Exists(videoFile))
                return;
            var player = new MediaPlayer
            {
                IsMuted = true,
                Volume = 0
            };
            try
            {
                var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                player.MediaOpened += (_, _) => opened.TrySetResult();
                player.MediaFailed += (_, e) => opened.TrySetException(e.ErrorException);
                player.Open(new Uri(videoFile));
                player.Play();
                await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
                RawFrame? video = null;
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    await Task.Delay(100);
                    video = CaptureAttachmentVideo(player);
                    if (video != null && video.Bgra.Where((v, i) => i % 4 != 3).Any(v => v > 0))
                        break;
                }

                if (video == null || !video.Bgra.Where((v, i) => i % 4 != 3).Any(v => v > 0))
                    throw new InvalidOperationException("Native video attachment did not decode a color frame");
                var videoResult = renderer.Render(
                    input,
                    null,
                    config,
                    anchors.Select(anchor => AttachmentGeometry.Place(attachment with { Scale = .5f }, anchor, video, input, config.Image)).ToArray()
                );
                view.Frame = Bitmap(videoResult);
                await capture(view, "overlay-video");
            }
            finally
            {
                player.Close();
            }
        }
        finally
        {
            pipeline.Update(original);
        }
    }
}
