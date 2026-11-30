using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task EffectSmoke(string? faceFixture, Func<FrameworkElement, string, Task> capture)
    {
        var original = pipeline.Settings;
        try
        {
            foreach (var id in EffectCatalog.Ids.Skip(3))
            {
                pipeline.Update(original with
                {
                    Effects = [EffectOptions.Create(id)]
                });
                expandedEffects.Add(id);
                page = "effects";
                BuildPage();
                pageScroll!.ScrollToHome();
                await capture(this, "effect-settings-" + id);
            }

            foreach (var shape in new[] {
                "rounded",
                "triangle",
                "diamond",
                "hexagon"
            }

            )
            {
                pipeline.Update(original with
                {
                    Effects = [EffectOptions.Create("mask") with { MaskShape = shape, MaskCornerRadius = .75f }]
                });
                expandedEffects.Add("mask");
                page = "effects";
                BuildPage();
                pageScroll!.ScrollToHome();
                await capture(this, "mask-shape-" + shape);
            }

            if (faceFixture == null)
                return;
            var photo = new BitmapImage(new Uri(Path.GetFullPath(faceFixture)));
            var converted = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
            var bytes = new byte[converted.PixelWidth * converted.PixelHeight * 4];
            converted.CopyPixels(bytes, converted.PixelWidth * 4, 0);
            var raw = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, converted.PixelWidth, converted.PixelHeight, bytes);
            using var renderer = new GpuRenderer();
            var auraSettings = new Settings
            {
                Effects = [EffectOptions.Create("aura")]
            };
            using var tracking = new TrackingEngine(() => auraSettings);
            tracking.Submit(raw);
            for (int i = 0; i < 200 && tracking.Mask == null && tracking.Segmentation.State != "error"; i++)
                await Task.Delay(50);
            if (tracking.Mask == null)
                throw new InvalidOperationException("Aura preview mask unavailable: " + tracking.Segmentation.Error);
            foreach (var id in EffectCatalog.Ids.Skip(3).Concat(new[] { "cartoon-outline" }))
            {
                var effect = EffectOptions.Create(id);
                if (id == "color_adjust")
                    effect = effect with
                    {
                        Gamma = 1.25f,
                        Contrast = 15,
                        Brightness = 5
                    };
                if (id == "crop")
                    effect = effect with
                    {
                        CropLeft = 12,
                        CropRight = 8,
                        CropTop = 15,
                        CropBottom = 5
                    };
                if (id == "transform")
                    effect = effect with
                    {
                        TransformScaleX = 75,
                        TransformScaleY = 75,
                        TransformRotation = 15,
                        TransformRotationX = 25,
                        TransformRotationY = -35,
                        TransformX = 6,
                        TransformFlipX = true
                    };
                raw = raw with
                {
                    CapturedMs = Clock.Ms
                };
                var result = renderer.Render(
                    raw,
                    id == "aura" ? tracking.Mask! with
                    {
                        CapturedMs = raw.CapturedMs
                    } : null,
                    new()
                    {
                        Effects = id == "cartoon-outline" ? [EffectOptions.Create("cartoon"), EffectOptions.Create("outline")] : [effect]
                    }
                );
                var bitmap = BitmapSource.Create(result.Width, result.Height, 96, 96, PixelFormats.Bgra32, null, result.Bgra, result.Width * 4);
                bitmap.Freeze();
                var view = new PreviewSurface
                {
                    Width = 640,
                    Height = 640,
                    Frame = bitmap
                };
                view.Measure(new Size(640, 640));
                view.Arrange(new Rect(0, 0, 640, 640));
                await capture(view, "effect-preview-" + id);
            }
        }
        finally
        {
            pipeline.Update(original);
        }
    }

    async Task GestureFeedbackSmoke(Func<FrameworkElement, string, Task> capture)
    {
        var original = pipeline.Settings;
        foreach (bool animations in new[] {
            true,
            false
        }

        )
        {
            pipeline.Update(original with
            {
                Ui = original.Ui with
                {
                    Animations = animations
                }
            });
            page = "pose";
            BuildPage();
            UpdateLayout();
            var view = gestureIndicators["builtin_pose_arm_raised:"];
            view.Card.BringIntoView();
            OnRecognitionActivity(new RecognitionEvent("recognition", "pose_arm_raised", "builtin_pose_arm_raised", "pose", "arm_raised", "any", ["left"], .95f, "ui-feedback", 1, Clock.Ms));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (view.Badge.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Gesture did not show feedback");
            await capture(this, animations ? "gesture-triggered" : "gesture-reduced-motion");
            await Task.Delay(1300);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (view.Badge.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Gesture feedback did not clear");
        }

        pipeline.Update(original);
    }

    async Task ResetSmoke(Func<FrameworkElement, string, Task> capture)
    {
        page = "settings";
        BuildPage();
        pageScroll!.ScrollToEnd();
        await capture(this, "settings-reset");
        var credentials = File.ReadAllBytes(Path.Combine(store.DirectoryPath, "credentials.json"));
        store.SavePreset("reset-check", pipeline.Settings);
        await ResetConfiguration(false);
        var fresh = store.Load();
        if (fresh.Effects.Length != 0 || fresh.Attachments.Length != 0 || fresh.Models.Face || fresh.Models.Hands || fresh.Models.Pose || fresh.Obs.AwayEnabled || !store.Presets().Contains("reset-check") || !File.ReadAllBytes(Path.Combine(store.DirectoryPath, "credentials.json")).SequenceEqual(credentials))
            throw new InvalidOperationException("Reset did not preserve preset/credentials or clear current config");
    }
}
