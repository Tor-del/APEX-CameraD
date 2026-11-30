namespace ApexCamera;

public static class EffectCatalog
{
    public static readonly string[] Ids = ["chromatic", "glitch", "scanlines", "vignette", "monochrome", "color_adjust", "letterbox", "sepia", "selective_color", "film_grain", "posterize", "pixelate", "outline", "cartoon", "pencil", "stained_glass", "ascii", "aura", "vhs", "mask", "disintegrate", "crop", "transform"];

    public static bool IsSupported(string? id) => id != null && Ids.Contains(id);
}
