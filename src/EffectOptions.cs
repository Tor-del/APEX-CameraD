namespace ApexCamera;

public sealed record EffectOptions
{
    public float CropLeft
    {
        get; init;
    }
    public float CropRight
    {
        get; init;
    }
    public float CropTop
    {
        get; init;
    }
    public float CropBottom
    {
        get; init;
    }
    public bool CropResize
    {
        get; init;
    }
    public float TransformScaleX { get; init; } = 100;
    public float TransformScaleY { get; init; } = 100;
    public float TransformRotationX { get; init; }
    public float TransformRotationY { get; init; }
    public float TransformZ { get; init; }
    public float PencilWidth { get; init; } = 1.5f;
    public float PencilDetail { get; init; } = 65;
    public float PencilContrast { get; init; } = 40;
    public float PencilTexture { get; init; } = 35;
    public bool PencilColor { get; init; }
    public int GlassCellSize { get; init; } = 24;
    public float GlassLeadWidth { get; init; } = 1.5f;
    public float GlassSaturation { get; init; } = 125;
    public int GlassColorLevels { get; init; } = 8;
    public string GlassLeadColor { get; init; } = "#18202A";
    public int AsciiCellSize { get; init; } = 12;
    public float AsciiContrast { get; init; } = 40;
    public bool AsciiColor { get; init; } = true;
    public bool AsciiLightBackground { get; init; }
    public float TransformX
    {
        get; init;
    }
    public float TransformY
    {
        get; init;
    }
    public float TransformRotation
    {
        get; init;
    }
    public bool TransformFlipX
    {
        get; init;
    }
    public bool TransformFlipY
    {
        get; init;
    }
    public float ParticleAmount { get; init; } = 50;
    public int ParticleDuration { get; init; } = 1400;
    public float ParticleSize { get; init; } = 6;
    public float ParticleTravel { get; init; } = 180;
    public string Id { get; init; } = "chromatic";
    public bool Enabled { get; init; } = true;
    public string Target { get; init; } = "frame";
    public float OffsetX { get; init; } = 3;
    public float OffsetY { get; init; } = 1;
    public bool Radial
    {
        get; init;
    }
    public float Modulation { get; init; } = 15;
    public float Intensity { get; init; } = 100;
    public float Weak { get; init; } = 30;
    public float Strong { get; init; } = 80;
    public float Probability { get; init; } = 15;
    public int MinDuration { get; init; } = 120;
    public int MaxDuration { get; init; } = 260;
    public int MinInterval { get; init; } = 1800;
    public int MaxInterval { get; init; } = 3500;
    public float Columns { get; init; } = 5;
    public int NoiseSize { get; init; } = 64;
    public float ColorShift { get; init; } = 3;
    public string Trigger { get; init; } = "random";
    public float Density { get; init; } = 125;
    public float Speed
    {
        get; init;
    }
    public float Gamma { get; init; } = 1;
    public float Contrast
    {
        get; init;
    }
    public float Brightness
    {
        get; init;
    }
    public float Hue
    {
        get; init;
    }
    public float VignetteRadius { get; init; } = .5f;
    public float VignetteSoftness { get; init; } = .8f;
    public float BarHeight { get; init; } = 12;
    public float MaskCornerRadius { get; init; } = .2f;
    public string MaskShape { get; init; } = "circle";
    public string MaskImage { get; init; } = "";
    public string MaskChannel { get; init; } = "auto";
    public float MaskScale { get; init; } = .9f;
    public float MaskX
    {
        get; init;
    }
    public float MaskY
    {
        get; init;
    }
    public float MaskRotation
    {
        get; init;
    }
    public float MaskFeather { get; init; } = 1;
    public bool MaskInvert
    {
        get; init;
    }
    public float GrainSize { get; init; } = 1;
    public float GrainSpeed { get; init; } = 30;
    public float GrainDirection { get; init; } = 90;
    public float GrainEvolution { get; init; } = 24;
    public float VhsShift { get; init; } = 12;
    public float VhsBandHeight { get; init; } = 3;
    public float VhsSpeed { get; init; } = 1;
    public int ColorLevels { get; init; } = 6;
    public int PixelSize { get; init; } = 12;
    public string AuraColor { get; init; } = "#66AAFF";
    public float AuraRadius { get; init; } = 35;
    public float AuraPulseSpeed { get; init; } = 1;
    public float AuraPulseAmount
    {
        get; init;
    }
    public float OutlineWidth { get; init; } = 1.5f;
    public float OutlineSensitivity { get; init; } = 60;
    public float OutlineSoftness { get; init; } = 20;
    public string OutlineColor { get; init; } = "#161616";
    public float CartoonRadius { get; init; } = 3;
    public float CartoonSmoothness { get; init; } = 65;
    public string KeyColor { get; init; } = "#FF0000";
    public float ColorTolerance { get; init; } = 10;
    public float ColorSoftness { get; init; } = 5;
    public float MinSaturation { get; init; } = 25;

    public static EffectOptions Create(string id) => new()
    {
        Id = id,
        Target = id == "aura" ? "person" : "frame",
        Intensity = id == "scanlines" ? 25 : id == "vignette" ? 60 : id == "aura" ? 70 : id == "film_grain" ? 15 : 100
    };

    public EffectOptions Normalize()
    {
        float left = Clamp(CropLeft, 0, 99), right = Clamp(CropRight, 0, 99), top = Clamp(CropTop, 0, 99), bottom = Clamp(CropBottom, 0, 99);
        float horizontal = Math.Max(1, (left + right) / 99), vertical = Math.Max(1, (top + bottom) / 99);
        return this with
        {
            CropLeft = left / horizontal,
            CropRight = right / horizontal,
            CropTop = top / vertical,
            CropBottom = bottom / vertical,
            TransformScaleX = Clamp(TransformScaleX, 10, 400),
            TransformScaleY = Clamp(TransformScaleY, 10, 400),
            TransformX = Clamp(TransformX, -100, 100),
            TransformY = Clamp(TransformY, -100, 100),
            TransformRotation = Clamp(TransformRotation, -180, 180),
            TransformRotationX = Clamp(TransformRotationX, -180, 180),
            TransformRotationY = Clamp(TransformRotationY, -180, 180),
            TransformZ = Clamp(TransformZ, -50, 300),
            PencilWidth = Clamp(PencilWidth, .5f, 4),
            PencilDetail = Clamp(PencilDetail, 0, 100),
            PencilContrast = Clamp(PencilContrast, 0, 100),
            PencilTexture = Clamp(PencilTexture, 0, 100),
            GlassCellSize = Math.Clamp(GlassCellSize, 8, 100),
            GlassLeadWidth = Clamp(GlassLeadWidth, .25f, 6),
            GlassSaturation = Clamp(GlassSaturation, 0, 200),
            GlassColorLevels = Math.Clamp(GlassColorLevels, 2, 32),
            GlassLeadColor = System.Text.RegularExpressions.Regex.IsMatch(GlassLeadColor ?? "", "^#[0-9a-fA-F]{6}$") ? GlassLeadColor! : "#18202A",
            AsciiCellSize = Math.Clamp(AsciiCellSize, 8, 48),
            AsciiContrast = Clamp(AsciiContrast, 0, 100),
            ParticleAmount = Clamp(ParticleAmount, 0, 100),
            ParticleDuration = Math.Clamp(ParticleDuration, 200, 10000),
            ParticleSize = Clamp(ParticleSize, 2, 32),
            ParticleTravel = Clamp(ParticleTravel, 20, 600),
            Target = Id == "aura" ? "person" : Id is not ("letterbox" or "mask" or "crop" or "transform") && Target is "person" or "background" ? Target : "frame",
            MaskCornerRadius = Clamp(MaskCornerRadius, 0, 1),
            MaskShape = MaskShape is "square" or "rounded" or "star" or "image" or "triangle" or "diamond" or "hexagon" ? MaskShape : "circle",
            MaskImage = MaskImage ?? "",
            MaskChannel = MaskChannel is "alpha" or "brightness" ? MaskChannel : "auto",
            MaskScale = Clamp(MaskScale, .05f, 2),
            MaskX = Clamp(MaskX, -1, 1),
            MaskY = Clamp(MaskY, -1, 1),
            MaskRotation = Clamp(MaskRotation, -180, 180),
            MaskFeather = Clamp(MaskFeather, 0, 40),
            GrainSize = Clamp(GrainSize, 1, 8),
            GrainSpeed = Clamp(GrainSpeed, 0, 300),
            GrainDirection = Clamp(GrainDirection, 0, 360),
            GrainEvolution = Clamp(GrainEvolution, 0, 60),
            VhsShift = Clamp(VhsShift, 0, 80),
            VhsBandHeight = Clamp(VhsBandHeight, 1, 40),
            VhsSpeed = Clamp(VhsSpeed, 0, 5),
            ColorLevels = Math.Clamp(ColorLevels, 2, 32),
            PixelSize = Math.Clamp(PixelSize, 2, 100),
            Hue = Clamp(Hue, -180, 180),
            AuraColor = System.Text.RegularExpressions.Regex.IsMatch(AuraColor ?? "", "^#[0-9a-fA-F]{6}$") ? AuraColor! : "#66AAFF",
            AuraRadius = Clamp(AuraRadius, 1, 160),
            AuraPulseSpeed = Clamp(AuraPulseSpeed, 0, 4),
            AuraPulseAmount = Clamp(AuraPulseAmount, 0, 100),
            OutlineWidth = Clamp(OutlineWidth, .5f, 32),
            OutlineSensitivity = Clamp(OutlineSensitivity, 0, 100),
            OutlineSoftness = Clamp(OutlineSoftness, 1, 100),
            OutlineColor = System.Text.RegularExpressions.Regex.IsMatch(OutlineColor ?? "", "^#[0-9a-fA-F]{6}$") ? OutlineColor! : "#161616",
            CartoonRadius = Clamp(CartoonRadius, 1, 8),
            CartoonSmoothness = Clamp(CartoonSmoothness, 0, 100),
            Gamma = Clamp(Gamma, .1f, 3),
            Contrast = Clamp(Contrast, -100, 100),
            Brightness = Clamp(Brightness, -100, 100),
            VignetteRadius = Clamp(VignetteRadius, 0, 1.4f),
            VignetteSoftness = Clamp(VignetteSoftness, .01f, 1.4f),
            BarHeight = Clamp(BarHeight, 0, 45),
            KeyColor = System.Text.RegularExpressions.Regex.IsMatch(KeyColor ?? "", "^#[0-9a-fA-F]{6}$") ? KeyColor! : "#FF0000",
            ColorTolerance = Clamp(ColorTolerance, 0, 180),
            ColorSoftness = Clamp(ColorSoftness, .1f, 90),
            MinSaturation = Clamp(MinSaturation, 0, 100),
            OffsetX = Clamp(OffsetX, -80, 80),
            OffsetY = Clamp(OffsetY, -80, 80),
            Modulation = Clamp(Modulation, 0, 100),
            Intensity = Clamp(Intensity, 0, 100),
            Weak = Clamp(Weak, 0, 100),
            Strong = Clamp(Strong, 0, 100),
            Probability = Clamp(Probability, 0, 100),
            Columns = Clamp(Columns, 1, 100),
            ColorShift = Clamp(ColorShift, 0, 50),
            MinDuration = Step(Math.Min(MinDuration, MaxDuration), 20, 3000, 20),
            MaxDuration = Step(Math.Max(MinDuration, MaxDuration), 20, 3000, 20),
            MinInterval = Step(Math.Min(MinInterval, MaxInterval), 100, 20000, 100),
            MaxInterval = Step(Math.Max(MinInterval, MaxInterval), 100, 20000, 100),
            NoiseSize = Step(NoiseSize, 16, 256, 16),
            Density = Clamp(Density, 5, 400),
            Speed = Clamp(Speed, -200, 200),
            Trigger = Trigger == "manual" ? "manual" : "random"
        };
    }

    public static float Clamp(float x, float min, float max) => float.IsFinite(x) ? Math.Clamp(x, min, max) : min;
    static int Step(int x, int min, int max, int step) => (int)Math.Round(Math.Clamp(x, min, max) / (double)step) * step;
}
