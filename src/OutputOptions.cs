using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace ApexCamera;

public sealed record ReturnAssemblyOptions(bool Enabled = false, int Duration = 1400, float ParticleSize = 6, float ParticleTravel = 180)
{
    public ReturnAssemblyOptions Normalize() => this with
    {
        Duration = Math.Clamp(Duration, 200, 10000),
        ParticleSize = EffectOptions.Clamp(ParticleSize, 2, 32),
        ParticleTravel = EffectOptions.Clamp(ParticleTravel, 20, 600)
    };
}

public sealed record ObsOptions(
    bool AwayEnabled = false,
    int AbsenceDelay = 3000,
    string AwayMode = "camera",
    string Color = "#253148",
    string Media = "",
    float Opacity = 1,
    string AwayEffect = "",
    string ReturnEffect = "",
    int TransitionDuration = 1400,
    EffectOptions[]? AwayEffects = null,
    int AwayDuration = -1,
    int ReturnDuration = -1,
    ReturnAssemblyOptions? ReturnAssembly = null,
    int ReturnDelay = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HoldCleanFrameUntilReturn = false,
    int EmptyFrameCaptureInterval = 2000
)
{
    [JsonIgnore]
    public bool UsesEmptyCameraFrame => AwayMode == "last_empty_frame" || AwayMode == "camera" && HoldCleanFrameUntilReturn;

    public ObsOptions Normalize(EffectOptions[]? legacyEffects = null)
    {
        var effects = AwayEffects;
        var mode = AwayMode == "camera" && HoldCleanFrameUntilReturn ? "last_empty_frame" : AwayMode;
        // Snapshot legacy selections once; subsequent edits never read the ordinary effect list.
        if (effects == null)
            effects = EffectCatalog.IsSupported(AwayEffect) ? [((legacyEffects ?? []).FirstOrDefault(e => e.Id == AwayEffect) ?? EffectOptions.Create(AwayEffect)) with
            {
                Enabled = true
            }

            ] : [];
        return this with
        {
            AwayEffects = effects.Where(e => e != null && EffectCatalog.IsSupported(e.Id)).DistinctBy(e => e.Id).Select(e => e.Normalize()).ToArray(),
            AwayEffect = "",
            ReturnEffect = "",
            AwayDuration = Math.Clamp(AwayDuration < 0 ? TransitionDuration : AwayDuration, 0, 10000),
            ReturnDuration = Math.Clamp(ReturnDuration < 0 ? TransitionDuration : ReturnDuration, 0, 10000),
            ReturnAssembly = (ReturnAssembly ?? new(Enabled: ReturnEffect == "reintegrate", Duration: TransitionDuration)).Normalize(),
            TransitionDuration = Math.Clamp(TransitionDuration, 200, 10000),
            AbsenceDelay = Math.Clamp(AbsenceDelay, 0, 60000),
            ReturnDelay = Math.Clamp(ReturnDelay, 0, 60000),
            EmptyFrameCaptureInterval = Math.Clamp(EmptyFrameCaptureInterval, 1000, 60000),
            AwayMode = mode is "camera" or "last_empty_frame" or "color" or "image" or "video" ? mode : "transparent",
            HoldCleanFrameUntilReturn = false,
            Color = Regex.IsMatch(Color ?? "", "^#[0-9a-fA-F]{6}$") ? Color! : "#253148",
            Media = Media ?? "",
            Opacity = EffectOptions.Clamp(Opacity, 0, 1)
        };
    }
}

public sealed record MediaAttachment
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Module { get; init; } = "face";
    public string Anchor { get; init; } = "head";
    public string Side { get; init; } = "any";
    public string Media { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public float OffsetX
    {
        get; init;
    }
    public float OffsetY
    {
        get; init;
    }
    public float Scale { get; init; } = 1;
    public float Rotation
    {
        get; init;
    }
    public bool FollowRotation { get; init; } = true;

    public MediaAttachment Normalize() => this with
    {
        Id = Regex.IsMatch(Id ?? "", "^[A-Za-z0-9_-]{1,64}$") ? Id! : Guid.NewGuid().ToString("N"),
        Anchor = AttachmentGeometry.Anchors(Module).Contains(Anchor) ? Anchor : AttachmentGeometry.Anchors(Module)[0],
        Side = Side is "left" or "right" ? Side : "any",
        Media = Media ?? "",
        OffsetX = EffectOptions.Clamp(OffsetX, -5, 5),
        OffsetY = EffectOptions.Clamp(OffsetY, -5, 5),
        Scale = EffectOptions.Clamp(Scale, .01f, 10),
        Rotation = EffectOptions.Clamp(Rotation, -180, 180)
    };
}

public sealed class AbsenceGate
{
    readonly object sync = new();
    double? since;
    double? returnSince;
    double last;
    bool active;

    public bool Active
    {
        get
        {
            lock (sync)
                return active;
        }
    }

    public void Reset()
    {
        lock (sync)
        {
            since = null;
            returnSince = null;
            active = false;
            last = 0;
        }
    }

    public bool Update(bool? present, double now, bool enabled, int delay, int returnDelay = 0)
    {
        lock (sync)
        {
            if (now < last || now - last > 2000)
                since = returnSince = null;
            last = now;
            if (!enabled)
            {
                since = returnSince = null;
                active = false;
                return false;
            }

            if (present == true)
            {
                since = null;
                if (!active)
                {
                    returnSince = null;
                    return false;
                }
                returnSince ??= now;
                if (now - returnSince >= returnDelay)
                {
                    active = false;
                    returnSince = null;
                }
                return active;
            }

            if (present == null)
            {
                since = returnSince = null;
                return active;
            }

            returnSince = null;
            since ??= now;
            if (now - since >= delay)
                active = true;
            return active;
        }
    }
}

public sealed record VirtualOutputOptions(bool ChromaKeyEnabled = false, string ChromaKeyColor = "#00FF00")
{
    public VirtualOutputOptions Normalize() => this with
    {
        ChromaKeyColor = Regex.IsMatch(ChromaKeyColor ?? "", "^#[0-9a-fA-F]{6}$") ? ChromaKeyColor! : "#00FF00"
    };

    public OutputFrame Composite(OutputFrame frame)
    {
        if (!ChromaKeyEnabled)
            return frame;
        var pixels = (byte[])frame.Bgra.Clone();
        int r = Convert.ToInt32(ChromaKeyColor.Substring(1, 2), 16), g = Convert.ToInt32(ChromaKeyColor.Substring(3, 2), 16), b = Convert.ToInt32(ChromaKeyColor.Substring(5, 2), 16);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3];
            pixels[i] = (byte)((pixels[i] * a + b * (255 - a) + 127) / 255);
            pixels[i + 1] = (byte)((pixels[i + 1] * a + g * (255 - a) + 127) / 255);
            pixels[i + 2] = (byte)((pixels[i + 2] * a + r * (255 - a) + 127) / 255);
            pixels[i + 3] = 255;
        }

        return frame with
        {
            Bgra = pixels
        };
    }
}
