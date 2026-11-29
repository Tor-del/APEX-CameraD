namespace ApexCamera;

public static class CaptureDemand
{
    public static bool Tracking(ISet<string> types, Settings settings)
    {
        var m = settings.Models;
        bool face = m.Face, hands = m.Hands, pose = m.Pose;
        return types.Contains("face") && face || types.Contains("hands") && hands || types.Contains("tracking") && pose || types.Contains("recognition") && settings.RecognitionRules.Any(r => r.Enabled && (r.Module == "face" && face || r.Module == "hands" && hands || r.Module == "pose" && pose)) || types.Contains("presence") && (settings.Background.Mode != "original" || settings.Effects.Any(e => e.Enabled && e.Target is "person" or "background"));
    }

    public static bool Needed(bool preview, bool browser, bool native, bool tracking = false) => preview || browser || native || tracking;
}
