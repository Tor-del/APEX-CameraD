using System.IO;
using System.Text.Json.Serialization;

namespace ApexCamera;

public sealed record CameraOptions(string DeviceId = "", int Width = 1280, int Height = 720, int Fps = 30, string Subtype = "");

public sealed record ImageOptions(bool Mirror = false, int Rotation = 0, float Zoom = 1, float CropX = 0, float CropY = 0, bool Enabled = true);

public sealed record BackgroundOptions(
    string Mode = "original",
    string Color = "#253148",
    string Media = "",
    float Blur = 12,
    float Softness = .12f,
    float Smoothing = .5f,
    int MaxMaskAge = 250
);

public sealed record RecognitionOptions(string Backend = "Auto", int Hz = 15, float Confidence = .5f)
{
    public RecognitionOptions Normalize() => this with
    {
        Backend = Backend is "CPU" or "GPU" ? Backend : "Auto",
        Hz = Math.Clamp(Hz, 1, 30),
        Confidence = EffectOptions.Clamp(Confidence, .1f, .95f)
    };
}

public sealed record ModelOptions(
    [property: JsonIgnore] bool Segmentation = false,
    bool Pose = false,
    bool Face = false,
    float FaceSmoothing = .35f,
    bool Hands = false,
    RecognitionOptions? FaceProcessing = null,
    RecognitionOptions? HandsProcessing = null,
    RecognitionOptions? PoseProcessing = null
)
{
    public RecognitionOptions Processing(string module) => module switch
    {
        "face" => FaceProcessing ?? new(Confidence: .6f),
        "hands" => HandsProcessing ?? new(Confidence: .65f),
        _ => PoseProcessing ?? new()
    };
}

public sealed record UiOptions(
    string Theme = "system",
    string Language = "ru",
    bool CloseToTray = false,
    bool Animations = true,
    bool ShowSkeleton = false,
    bool ShowFaceLandmarks = true,
    bool ShowHandLandmarks = true,
    bool StartMinimized = false,
    bool StartWithWindows = false,
    bool ConfirmExit = true,
    string SkippedRelease = "",
    bool VirtualCameraEnabled = true,
    bool CaptureWasRunning = false
);

public sealed record Settings
{
    // Away fields retain their serialized location for compatibility with existing presets.
    public ObsOptions Obs { get; init; } = new();

    [JsonIgnore]
    public ImageOptions ActiveImage => Image.Enabled ? Image : new();

    public SourceCropOptions SourceCrop { get; init; } = new();
    public VirtualOutputOptions VirtualOutput { get; init; } = new();
    public MediaAttachment[] Attachments { get; init; } = [];
    public RecognitionRule[] RecognitionRules { get; init; } = RecognitionCatalog.Defaults();

    [JsonIgnore]
    public bool NeedsSegmentation => Obs.AwayEnabled || Background.Mode != "original" || Effects.Any(e => e.Enabled && e.Target is "person" or "background");

    public int SchemaVersion { get; init; } = 1;
    public CameraOptions Camera { get; init; } = new();
    public ImageOptions Image { get; init; } = new();
    public EffectOptions[] Effects { get; init; } = [];
    public BackgroundOptions Background { get; init; } = new();
    public ModelOptions Models { get; init; } = new();
    public UiOptions Ui { get; init; } = new();
    public int OutputFps { get; init; } = 30;
    public bool BrowserOutputEnabled
    {
        get; init;
    }

    public Settings Normalize()
    {
        if (SchemaVersion != 1)
            throw new InvalidDataException("Unsupported settings schema");
        var camera = Camera ?? new();
        var image = Image ?? new();
        var background = Background ?? new();
        var models = Models ?? new();
        var ui = Ui ?? new();
        return this with
        {
            Camera = NormalizeCamera(camera),
            Image = NormalizeImage(image),
            Effects = (Effects ?? []).Where(e => e != null && EffectCatalog.IsSupported(e.Id)).DistinctBy(e => e.Id).Select(e => e.Normalize()).ToArray(),
            Background = NormalizeBackground(background),
            SourceCrop = (SourceCrop ?? new()).Normalize(),
            VirtualOutput = (VirtualOutput ?? new()).Normalize(),
            Obs = (Obs ?? new()).Normalize(Effects),
            Attachments = (Attachments ?? []).Where(a => a != null && a.Module is "face" or "hands" or "pose").Select(a => a.Normalize()).DistinctBy(a => a.Id)
            .ToArray(),
            RecognitionRules = RecognitionCatalog.Normalize(RecognitionRules),
            Models = NormalizeModels(models, background),
            Ui = NormalizeUi(ui),
            OutputFps = Math.Clamp(OutputFps, 1, 60)
        };
    }

    static CameraOptions NormalizeCamera(CameraOptions camera) => camera with
    {
        Width = Math.Clamp(camera.Width, 160, 3840),
        Height = Math.Clamp(camera.Height, 120, 2160),
        Fps = Math.Clamp(camera.Fps, 1, 60),
        Subtype = System.Text.RegularExpressions.Regex.IsMatch(camera.Subtype ?? "", "^[A-Za-z0-9_-]{0,32}$") ? (camera.Subtype ?? "").ToUpperInvariant() : ""
    };

    static ImageOptions NormalizeImage(ImageOptions image) => image with
    {
        Rotation = image.Rotation is 90 or 180 or 270 ? image.Rotation : 0,
        Zoom = EffectOptions.Clamp(image.Zoom, 1, 4),
        CropX = EffectOptions.Clamp(image.CropX, -1, 1),
        CropY = EffectOptions.Clamp(image.CropY, -1, 1)
    };

    static BackgroundOptions NormalizeBackground(BackgroundOptions background) => background with
    {
        Mode = background.Mode is "transparent" or "blur" or "color" or "image" or "video" ? background.Mode : "original",
        Color = System.Text.RegularExpressions.Regex.IsMatch(background.Color ?? "", "^#[0-9a-fA-F]{6}$") ? background.Color! : "#253148",
        Media = background.Media ?? "",
        Blur = EffectOptions.Clamp(background.Blur, 0, 40),
        Softness = EffectOptions.Clamp(background.Softness, .01f, .5f),
        Smoothing = EffectOptions.Clamp(background.Smoothing, 0, .95f),
        MaxMaskAge = Math.Clamp(background.MaxMaskAge, 50, 1000)
    };

    ModelOptions NormalizeModels(ModelOptions models, BackgroundOptions background) => models with
    {
        // Use the original settings here, as before normalization. In particular,
        // Obs migration must not change which effects request segmentation.
        Segmentation = Obs?.AwayEnabled == true
            || background.Mode is "transparent" or "blur" or "color" or "image" or "video"
            || (Effects ?? []).Any(effect => effect != null
                && effect.Enabled
                && EffectCatalog.IsSupported(effect.Id)
                && effect.Id is not ("letterbox" or "mask" or "crop" or "transform")
                && effect.Target is "person" or "background"),
        FaceProcessing = models.Processing("face").Normalize(),
        HandsProcessing = models.Processing("hands").Normalize(),
        PoseProcessing = models.Processing("pose").Normalize(),
        FaceSmoothing = EffectOptions.Clamp(models.FaceSmoothing, 0, .9f)
    };

    static UiOptions NormalizeUi(UiOptions ui) => ui with
    {
        Theme = ui.Theme is "light" or "dark" ? ui.Theme : "system",
        Language = ui.Language == "en" ? "en" : "ru"
    };
}
