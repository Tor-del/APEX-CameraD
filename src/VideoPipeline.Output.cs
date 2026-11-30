using System.Security.Cryptography;
using System.Text;

namespace ApexCamera;

public sealed partial class VideoPipeline
{
    public const string PresenceMediaId = "@presence";
    readonly AbsenceGate absence = new();
    readonly PresenceTransition presenceTransition = new();
    int presenceReset;
    int awayMediaNeeded;

    public bool AwayOutputNeeded => AwayActive || Volatile.Read(ref awayMediaNeeded) != 0;

    public AttachmentMedia PresenceMedia { get; } = new();

    RawFrame? PresenceVideo(Settings config)
    {
        try
        {
            return config.Obs.Media == "" ? null : PresenceMedia.Get(new()
            {
                Id = PresenceMediaId,
                Media = config.Obs.Media
            });
        }
        catch (Exception e)
        {
            PresenceMedia.Errors[PresenceMediaId] = e.Message;
            return null;
        }
    }

    public AttachmentMedia AttachmentMedia { get; } = new();
    public bool? PersonPresent
    {
        get; private set;
    }

    public bool AwayActive => absence.Active;

    public static bool? DetectPresence(RawFrame frame, Settings settings, MaskFrame? mask, FaceTrackingResult? face, HandTrackingResult? hands, TrackingResult? pose)
    {
        bool Fresh(double time, int hz) => frame.CapturedMs >= time && frame.CapturedMs - time <= Math.Max(1000, 2000d / hz);
        if (settings.Models.Face && face is { State: "present" } && Fresh(face.CapturedMs, settings.Models.Processing("face").Hz))
            return true;
        if (settings.Models.Hands && hands is { State: "present" } && Fresh(hands.CapturedMs, settings.Models.Processing("hands").Hz))
            return true;
        if (settings.Models.Pose && pose is { State: "present" } && Fresh(pose.CapturedMs, settings.Models.Processing("pose").Hz))
            return true;
        if (mask == null || mask.Values.Length == 0 || !Fresh(mask.CapturedMs, 15))
            return null;
        return mask.Values.Count(v => float.IsFinite(v) && v >= .6f) >= Math.Max(1, mask.Values.Length * .02f);
    }

    void UpdatePresence(RawFrame frame, Settings config, MaskFrame? mask)
    {
        PersonPresent = config.Obs.AwayEnabled ? DetectPresence(frame, config, mask, Tracking.LatestFace, Tracking.LatestHands, Tracking.Latest) : null;
        absence.Update(PersonPresent, frame.CapturedMs, config.Obs.AwayEnabled, config.Obs.AbsenceDelay, config.Obs.ReturnDelay);
    }

    List<OverlayLayer> AttachmentLayers(RawFrame frame, Settings config)
    {
        AttachmentMedia.Prune(config.Attachments);
        var layers = new List<OverlayLayer>();
        var face = Tracking.LatestFace;
        var hands = Tracking.LatestHands;
        var pose = Tracking.Latest;
        foreach (var attachment in config.Attachments.Where(a => a.Enabled && a.Media != ""))
            try
            {
                var anchors = AttachmentGeometry.Resolve(attachment, frame, config, face, hands, pose);
                if (anchors.Length == 0)
                    continue;
                var media = AttachmentMedia.Get(attachment);
                if (media == null)
                    continue;
                foreach (var anchor in anchors)
                    layers.Add(AttachmentGeometry.Place(attachment, anchor, media, frame, config.Image));
            }
            catch (Exception e)
            {
                AttachmentMedia.Errors[attachment.Id] = e.Message;
            }

        return layers;
    }

    public static string ObsMediaKey(ObsOptions options) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(options.AwayMode + "|" + options.Media)))[..16];

    public object ObsState()
    {
        var s = Settings;
        string key = ObsMediaKey(s.Obs);
        bool captureRunning = CameraState == "running" && Clock.Ms - LastCapturedMs < 1500;
        bool running = s.BrowserOutputEnabled && (captureRunning || NeedsPng?.Invoke() == true);
        return new
        {
            composited = true,
            running,
            enabled = s.Obs.AwayEnabled,
            opacity = s.Obs.Opacity,
            away = captureRunning && s.Obs.AwayEnabled && AwayActive,
            mode = s.Obs.AwayMode,
            color = s.Obs.Color,
            mediaKey = key,
            hasMedia = s.Obs.Media != "",
            personPresent = PersonPresent
        };
    }
}
