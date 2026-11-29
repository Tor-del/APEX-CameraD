namespace ApexCamera;

public sealed record VirtualVideoFormat(int Width = 1280, int Height = 720, int Fps = 30)
{
    public static VirtualVideoFormat From(Settings settings, CameraMode? actual)
    {
        var crop = settings.SourceCrop.OutputSize(actual?.Width ?? settings.Camera.Width, actual?.Height ?? settings.Camera.Height);
        int w = crop.Width, h = crop.Height;
        return settings.ActiveImage.Rotation is 90 or 270 ? new(h, w, actual?.Fps ?? settings.Camera.Fps) : new(w, h, actual?.Fps ?? settings.Camera.Fps);
    }

    public void Validate()
    {
        if (Width < 2 || Height < 2 || Width > 3840 || Height > 3840 || (long)Width * Height > 3840L * 2160 || Width % 2 != 0 || Height % 2 != 0 || Fps is < 1 or > 60)
            throw new ArgumentException("Virtual camera requires an even frame size up to 4K and 1–60 FPS");
    }

    public string Label => $"{Width} × {Height} · {Fps} FPS";
}
