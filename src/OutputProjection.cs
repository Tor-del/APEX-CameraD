using System.Numerics;

namespace ApexCamera;

// Shared plane basis for GPU rendering and CPU projection of the away-effect mask.
internal readonly record struct OutputProjection(Vector3 AxisX, Vector3 AxisY, Vector3 Normal, float Distance, float Depth)
{
    public static OutputProjection Create(EffectOptions effect, int width, int height)
    {
        float strength = effect.Intensity / 100;
        float x = effect.TransformRotationX * strength * MathF.PI / 180;
        float y = effect.TransformRotationY * strength * MathF.PI / 180;
        float z = effect.TransformRotation * strength * MathF.PI / 180;
        float sx = MathF.Sin(x), cx = MathF.Cos(x), sy = MathF.Sin(y), cy = MathF.Cos(y), sz = MathF.Sin(z), cz = MathF.Cos(z);
        float distance = 2 * Math.Max(width, height);
        return new(
            new(cz * cy, sz * cy, -sy),
            new(cz * sy * sx - sz * cx, sz * sy * sx + cz * cx, cy * sx),
            new(cz * sy * cx + sz * sx, sz * sy * cx - cz * sx, cy * cx),
            distance, distance * effect.TransformZ * strength / 100);
    }

    public bool TryUnproject(Vector2 point, out Vector2 local)
    {
        var ray = new Vector3(point, Distance);
        float denominator = Vector3.Dot(Normal, ray);
        local = default;
        if (MathF.Abs(Normal.Z) < .00001f || MathF.Abs(denominator) < Distance * .00001f)
            return false;
        float t = Normal.Z * (Distance + Depth) / denominator;
        if (t < .02f || !float.IsFinite(t))
            return false;
        var hit = ray * t - new Vector3(0, 0, Distance + Depth);
        local = new(Vector3.Dot(hit, AxisX), Vector3.Dot(hit, AxisY));
        return true;
    }
}
