using System.Numerics;

namespace ApexCamera;

// Projects source segmentation into the already processed output for a second effect group.
public static class OutputMask
{
    public static MaskFrame? Project(MaskFrame? mask, RawFrame source, Settings settings)
    {
        if (mask == null || mask.Number > source.Number || mask.CapturedMs > source.CapturedMs || Clock.Ms - mask.CapturedMs > settings.Background.MaxMaskAge)
            return null;
        int outputWidth = settings.ActiveImage.Rotation is 90 or 270 ? source.Height : source.Width, outputHeight = settings.ActiveImage.Rotation is 90 or 270 ? source.Width : source.Height;
        int w = Math.Max(1, (int)(256f * outputWidth / Math.Max(outputWidth, outputHeight))), h = Math.Max(1, (int)(256f * outputHeight / Math.Max(outputWidth, outputHeight)));
        var values = new float[w * h];
        var image = settings.ActiveImage;
        var bars = settings.Effects.FirstOrDefault(e => e.Enabled && e.Id == "letterbox");
        var crop = settings.Effects.FirstOrDefault(e => e.Enabled && e.Intensity > 0 && e.Id == "crop");
        var transform = settings.Effects.FirstOrDefault(e => e.Enabled && e.Intensity > 0 && e.Id == "transform");
        var projection = transform == null ? default : OutputProjection.Create(transform, outputWidth, outputHeight);
        bool spatial = transform != null && (transform.TransformRotationX != 0 || transform.TransformRotationY != 0 || transform.TransformZ != 0);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var uv = new Vector2((x + .5f) / w, (y + .5f) / h);
                if (transform != null)
                {
                    float a = transform.Intensity / 100;
                    var size = new Vector2(outputWidth, outputHeight);
                    var p = (uv - new Vector2(.5f) - new Vector2(transform.TransformX, transform.TransformY) * (a / 100)) * size;
                    if (spatial)
                    {
                        if (!projection.TryUnproject(p, out p)) continue;
                    }
                    else
                    {
                        float angle = transform.TransformRotation * a * MathF.PI / 180, c = MathF.Cos(angle), s = MathF.Sin(angle);
                        p = new(c * p.X + s * p.Y, -s * p.X + c * p.Y);
                    }
                    uv = p / (size * new Vector2(1 + (transform.TransformScaleX / 100 - 1) * a, 1 + (transform.TransformScaleY / 100 - 1) * a)) * new Vector2(transform.TransformFlipX ? -1 : 1, transform.TransformFlipY ? -1 : 1) + new Vector2(.5f);
                    if (uv.X < 0 || uv.Y < 0 || uv.X > 1 || uv.Y > 1)
                        continue;
                }

                if (crop != null)
                {
                    float a = crop.Intensity / 10000;
                    var min = new Vector2(crop.CropLeft, crop.CropTop) * a;
                    var max = Vector2.One - new Vector2(crop.CropRight, crop.CropBottom) * a;
                    if (crop.CropResize)
                        uv = min + uv * (max - min);
                    else if (uv.X < min.X || uv.Y < min.Y || uv.X > max.X || uv.Y > max.Y)
                        continue;
                }

                if (uv.X < 0 || uv.Y < 0 || uv.X > 1 || uv.Y > 1)
                    continue;
                if (bars != null && (uv.Y < bars.BarHeight / 100 || uv.Y > 1 - bars.BarHeight / 100))
                    continue;
                var p2 = (uv - new Vector2(.5f)) / image.Zoom;
                p2 = image.Rotation switch
                {
                    90 => new(p2.Y, -p2.X),
                    180 => -p2,
                    270 => new(-p2.Y, p2.X),
                    _ => p2
                };
                if (image.Mirror)
                    p2.X = -p2.X;
                p2 += new Vector2(image.CropX, image.CropY) * (.5f - .5f / image.Zoom) + new Vector2(.5f);
                int sx = Math.Clamp((int)(p2.X * mask.Width), 0, mask.Width - 1), sy = Math.Clamp((int)(p2.Y * mask.Height), 0, mask.Height - 1);
                values[y * w + x] = mask.Values[sy * mask.Width + sx];
            }

        return new(mask.Number, mask.CapturedMs, w, h, values);
    }
}
