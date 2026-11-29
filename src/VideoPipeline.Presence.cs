using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed partial class VideoPipeline
{
    string? awayMediaPath;
    OutputFrame? awayCleanPlate;

    OutputFrame ApplyPresence(OutputFrame cameraFrame, RawFrame source, Settings config, PresenceMix mix, MaskFrame? captureMask)
    {
        Volatile.Write(ref awayMediaNeeded, mix.AwayAmount > 0 ? 1 : 0);
        var options = config.Obs;
        if (AwayActive && PersonPresent == false)
            awayCleanPlate = cameraFrame;
        if (mix.AwayAmount <= 0 && mix.AssemblyProgress >= 1)
            return cameraFrame;
        MaskFrame? mask = null;
        if (mix.AssemblyProgress < 1 || (options.AwayEffects ?? []).Any(e => e.Enabled && e.Target != "frame"))
            mask = OutputMask.Project(captureMask, source, config);
        if (mix.AssemblyProgress < 1)
        {
            var assembly = options.ReturnAssembly!;
            cameraFrame = renderer.RenderProcessed(
                cameraFrame,
                [EffectOptions.Create("disintegrate") with { Target = "person", ParticleAmount = (1 - mix.AssemblyProgress) * 100, ParticleSize = assembly.ParticleSize, ParticleTravel = assembly.ParticleTravel }],
                mask,
                isolateState: true
            );
            if (awayCleanPlate is { } plate && plate.Width == cameraFrame.Width && plate.Height == cameraFrame.Height)
                cameraFrame = renderer.OverFrames(plate, cameraFrame);
        }

        if (mix.AwayAmount <= 0)
            return cameraFrame;
        awayRenderer ??= new(softwareRenderer);
        if (Interlocked.Exchange(ref pendingAwayGlitch, 0) != 0)
            awayRenderer.Trigger();
        OutputFrame absent;
        if (options.AwayMode == "camera")
            absent = awayRenderer.RenderProcessed(cameraFrame, options.AwayEffects ?? [], mask);
        else
        {
            PrepareAwayMedia(config);
            var replacement = config with
            {
                Background = config.Background with
                {
                    Mode = options.AwayMode,
                    Color = options.Color,
                    Media = options.Media
                },
                Effects = options.AwayEffects ?? [],
                Attachments = []
            };
            absent = awayRenderer.Render(source, new(source.Number, source.CapturedMs, 1, 1, [0]), replacement);
        }

        return renderer.BlendFrames(cameraFrame, absent, mix.AwayAmount);
    }

    void PrepareAwayMedia(Settings config)
    {
        var options = config.Obs;
        string key = options.AwayMode + "|" + options.Media;
        if (awayMediaPath != key)
        {
            awayMediaPath = key;
            awayRenderer!.SetBackground(1, 1, [0, 0, 0, 0]);
            PresenceMedia.Errors.TryRemove(PresenceMediaId, out _);
            if (options.AwayMode == "image" && options.Media != "")
                try
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.UriSource = new Uri(Path.GetFullPath(options.Media));
                    image.EndInit();
                    image.Freeze();
                    var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
                    var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
                    converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
                    awayRenderer.SetBackground(converted.PixelWidth, converted.PixelHeight, pixels);
                }
                catch (Exception e)
                {
                    PresenceMedia.Errors[PresenceMediaId] = e.Message;
                }
        }

        if (options.AwayMode == "video")
        {
            var video = PresenceVideo(config);
            if (video != null)
                awayRenderer!.SetBackground(video.Width, video.Height, video.Bgra);
            else
                awayRenderer!.SetBackground(1, 1, [0, 0, 0, 0]);
        }
    }
}
