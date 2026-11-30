using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed partial class VideoPipeline
{
    string? awayMediaPath;
    OutputFrame? awayCleanPlate;
    OutputFrame? verifiedAwayPlate, blankAwayPlate;
    readonly EmptyFrameCapture emptyFrameCapture = new();
    public bool HasCleanCameraFrame => Volatile.Read(ref verifiedAwayPlate) != null;

    OutputFrame HeldCameraFrame(OutputFrame current)
    {
        if (verifiedAwayPlate is { } plate && plate.Width == current.Width && plate.Height == current.Height)
            return plate with { Number = current.Number, CapturedMs = current.CapturedMs };
        // A previous resolution is never a valid fallback for a new output canvas.
        if (verifiedAwayPlate != null)
        {
            verifiedAwayPlate = null;
            emptyFrameCapture.Reset();
        }
        if (blankAwayPlate == null || blankAwayPlate.Width != current.Width || blankAwayPlate.Height != current.Height)
            blankAwayPlate = new(current.Number, current.CapturedMs, current.Width, current.Height, new byte[current.Bgra.Length]);
        return blankAwayPlate with { Number = current.Number, CapturedMs = current.CapturedMs };
    }

    OutputFrame ApplyPresence(OutputFrame cameraFrame, RawFrame source, Settings config, PresenceMix mix, MaskFrame? captureMask)
    {
        Volatile.Write(ref awayMediaNeeded, mix.AwayAmount > 0 ? 1 : 0);
        var options = config.Obs;
        bool keepClean = options.AwayEnabled && options.UsesEmptyCameraFrame;
        // Preserve an empty image learned during the absence-confirmation delay.
        // Starting away mode must not discard it just as the person returns.
        if (!keepClean || (!AwayActive && mix.AwayAmount <= 0 && mix.AssemblyProgress >= 1 && PersonPresent == true))
        {
            verifiedAwayPlate = null;
            emptyFrameCapture.Reset();
        }
        if (keepClean && emptyFrameCapture.Update(captureMask, source, PersonPresent, options.EmptyFrameCaptureInterval) is { SourceFrame: { } checkedSource } approved)
        {
            // The historical source and its exact mask are already confirmed.
            // Rebase only this offline render's timestamps so normal mask-age
            // checks do not discard a valid mask during the confirmation wait.
            verifiedAwayPlate = renderer.Render(checkedSource with { CapturedMs = source.CapturedMs },
                approved with { CapturedMs = source.CapturedMs }, config, []);
        }
        if (AwayActive && PersonPresent == false)
            awayCleanPlate = cameraFrame;
        bool holding = keepClean && (AwayActive || mix.AwayAmount > 0);
        if (holding)
            cameraFrame = HeldCameraFrame(cameraFrame);
        if (mix.AwayAmount <= 0 && mix.AssemblyProgress >= 1)
            return cameraFrame;
        MaskFrame? mask = null;
        if (holding)
            mask = new(cameraFrame.Number, cameraFrame.CapturedMs, 1, 1, [0]);
        else if (mix.AssemblyProgress < 1 || (options.AwayEffects ?? []).Any(e => e.Enabled && e.Target != "frame"))
            mask = OutputMask.Project(captureMask, source, config);
        if (mix.AssemblyProgress < 1 && !holding)
        {
            var assembly = options.ReturnAssembly!;
            cameraFrame = renderer.RenderProcessed(
                cameraFrame,
                [EffectOptions.Create("disintegrate") with { Target = "person", ParticleAmount = (1 - mix.AssemblyProgress) * 100, ParticleSize = assembly.ParticleSize, ParticleTravel = assembly.ParticleTravel }],
                mask,
                isolateState: true
            );
            var backgroundPlate = keepClean ? verifiedAwayPlate : awayCleanPlate;
            if (backgroundPlate is { } plate && plate.Width == cameraFrame.Width && plate.Height == cameraFrame.Height)
                cameraFrame = renderer.OverFrames(plate, cameraFrame);
        }

        if (mix.AwayAmount <= 0)
            return cameraFrame;
        awayRenderer ??= new(softwareRenderer);
        if (Interlocked.Exchange(ref pendingAwayGlitch, 0) != 0)
            awayRenderer.Trigger();
        OutputFrame absent;
        if (options.AwayMode is "camera" or "last_empty_frame")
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
                awayRenderer!.SetVideoBackground(video);
            else
                awayRenderer!.SetBackground(1, 1, [0, 0, 0, 0]);
        }
    }
}
