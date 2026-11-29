using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Numerics;

namespace ApexCamera;

public sealed record HandPoint(int Index, float X, float Y, float Z);

public sealed record HandObservation(string Side, float RightProbability, float Confidence, string Gesture, HandPoint[] Landmarks);

public sealed record HandTrackingResult(
    int SchemaVersion,
    string SessionId,
    long FrameNumber,
    double CapturedMs,
    DateTimeOffset CapturedUtc,
    double CompletedMs,
    string State,
    string Module,
    HandObservation[] Hands,
    ImageOptions OutputTransform
);

// MediaPipe palm detector + aligned 21-point crop, adapted from OpenCV Zoo.
// Independent of the body model: hands need no visible shoulders, face or legs.
public sealed class HandInference : IDisposable
{
    readonly InferenceSession detector, landmarks;
    static readonly Vector2[] Anchors = CreateAnchors();

    sealed record Palm(Vector2 Center, Vector2 Size, Vector2[] Points, float Score);

    public HandInference(Func<string, InferenceSession> load)
    {
        detector = load("palm_detector");
        try
        {
            landmarks = load("hand_landmarks");
        }
        catch
        {
            detector.Dispose();
            throw;
        }
    }

    static Vector2[] CreateAnchors()
    {
        var list = new List<Vector2>();
        foreach (var (stride, count) in new[] {
            (8, 2),
            (16, 6)
        }

        )
        {
            int cells = 192 / stride;
            for (int y = 0; y < cells; y++)
                for (int x = 0; x < cells; x++)
                    for (int n = 0; n < count; n++)
                        list.Add(new((x + .5f) / cells, (y + .5f) / cells));
        }

        return list.ToArray();
    }

    static float Sigmoid(float x) => 1 / (1 + MathF.Exp(-Math.Clamp(x, -80, 80)));

    static void Rgb(RawFrame f, float x, float y, Span<float> rgb)
    {
        if (x < 0 || y < 0 || x > f.Width - 1 || y > f.Height - 1)
        {
            rgb.Clear();
            return;
        }

        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, f.Width - 1), y1 = Math.Min(y0 + 1, f.Height - 1);
        float ax = x - x0, ay = y - y0;
        for (int c = 0; c < 3; c++)
            rgb[c] = float.Lerp(
                float.Lerp(f.Bgra[(y0 * f.Width + x0) * 4 + 2 - c], f.Bgra[(y0 * f.Width + x1) * 4 + 2 - c], ax),
                float.Lerp(f.Bgra[(y1 * f.Width + x0) * 4 + 2 - c], f.Bgra[(y1 * f.Width + x1) * 4 + 2 - c], ax),
                ay
            ) / 255;
    }

    static float Iou(Palm a, Palm b)
    {
        var size = Vector2.Max(Vector2.Zero, Vector2.Min(a.Center + a.Size / 2, b.Center + b.Size / 2) - Vector2.Max(a.Center - a.Size / 2, b.Center - b.Size / 2));
        float area = size.X * size.Y;
        return area / Math.Max(.0001f, a.Size.X * a.Size.Y + b.Size.X * b.Size.Y - area);
    }

    Palm[] Detect(RawFrame f)
    {
        float scale = Math.Min(192f / f.Width, 192f / f.Height), px = (192 - f.Width * scale) / 2, py = (192 - f.Height * scale) / 2;
        var input = new float[192 * 192 * 3];
        for (int y = 0; y < 192; y++)
            for (int x = 0; x < 192; x++)
                Rgb(f, (x + .5f - px) / scale - .5f, (y + .5f - py) / scale - .5f, input.AsSpan((y * 192 + x) * 3, 3));
        using var outputs = detector.Run([NamedOnnxValue.CreateFromTensor(detector.InputMetadata.Keys.Single(), new DenseTensor<float>(input, [1, 192, 192, 3]))]);
        var boxes = outputs.First(o => o.AsTensor<float>().Length == Anchors.Length * 18).AsTensor<float>().ToArray();
        var scores = outputs.First(o => o.AsTensor<float>().Length == Anchors.Length).AsTensor<float>().ToArray();
        Vector2 FromInput(float x, float y) => new((x - px) / scale, (y - py) / scale);
        var candidates = new List<Palm>();
        for (int i = 0; i < Anchors.Length; i++)
        {
            float score = Sigmoid(scores[i]);
            if (score < .6f)
                continue;
            int b = i * 18;
            var a = Anchors[i] * 192;
            var size = new Vector2(boxes[b + 2], boxes[b + 3]) / scale;
            if (size.X < 8 || size.Y < 8)
                continue;
            var points = new Vector2[7];
            for (int j = 0; j < 7; j++)
                points[j] = FromInput(boxes[b + 4 + j * 2] + a.X, boxes[b + 5 + j * 2] + a.Y);
            candidates.Add(new(FromInput(boxes[b] + a.X, boxes[b + 1] + a.Y), size, points, score));
        }

        var selected = new List<Palm>();
        foreach (var p in candidates.OrderByDescending(p => p.Score))
        {
            if (selected.All(q => Iou(p, q) < .3f))
                selected.Add(p);
            if (selected.Count == 2)
                break;
        }

        return selected.ToArray();
    }

    public HandTrackingResult Process(RawFrame f, string session, Settings settings)
    {
        var hands = new List<HandObservation>();
        foreach (var palm in Detect(f))
        {
            var up = palm.Points[2] - palm.Points[0];
            if (up.Length() < 2)
                continue;
            up = Vector2.Normalize(up);
            var right = new Vector2(-up.Y, up.X);
            var down = -up;
            var aligned = palm.Points.Select(p => new Vector2(Vector2.Dot(p, right), Vector2.Dot(p, down))).ToArray();
            var min = aligned.Aggregate(Vector2.Min);
            var max = aligned.Aggregate(Vector2.Max);
            var size = max - min;
            float side = Math.Max(size.X, size.Y) * 3;
            if (side < 16)
                continue;
            var center = (min + max) / 2 - new Vector2(0, .4f * size.Y);
            Vector2 Source(float x, float y)
            {
                var q = center + new Vector2(x - .5f, y - .5f) * side;
                return right * q.X + down * q.Y;
            }

            var input = new float[224 * 224 * 3];
            for (int y = 0; y < 224; y++)
                for (int x = 0; x < 224; x++)
                {
                    var p = Source((x + .5f) / 224, (y + .5f) / 224);
                    Rgb(f, p.X - .5f, p.Y - .5f, input.AsSpan((y * 224 + x) * 3, 3));
                }

            using var output = landmarks.Run([NamedOnnxValue.CreateFromTensor(landmarks.InputMetadata.Keys.Single(), new DenseTensor<float>(input, [1, 224, 224, 3]))]);
            var confidence = output.First(o => o.Name == "Identity_1").AsTensor<float>().First();
            if (!float.IsFinite(confidence) || confidence < settings.Models.Processing("hands").Confidence)
                continue;
            var coords = output.First(o => o.Name == "Identity").AsTensor<float>().ToArray();
            var world = output.First(o => o.Name == "Identity_3").AsTensor<float>().ToArray();
            float probability = output.First(o => o.Name == "Identity_2").AsTensor<float>().First();
            if (coords.Length != 63 || world.Length != 63 || coords.Any(v => !float.IsFinite(v)))
                throw new InvalidOperationException("Unexpected hand landmark output");
            var points = new HandPoint[21];
            for (int i = 0; i < 21; i++)
            {
                var p = Source(coords[i * 3] / 224, coords[i * 3 + 1] / 224);
                points[i] = new(i, p.X / f.Width, p.Y / f.Height, coords[i * 3 + 2] * side / 224 / f.Width);
            }

            var xyz = Enumerable.Range(0, 21).Select(i => new Vector3(world[i * 3], world[i * 3 + 1], world[i * 3 + 2])).ToArray();
            hands.Add(new(probability > .5f ? "right" : "left", probability, confidence, HandGestures.Classify(xyz, points, f.Width / (float)f.Height), points));
        }

        return new(
            1,
            session,
            f.Number,
            f.CapturedMs,
            f.CapturedUtc,
            Clock.Ms,
            hands.Count > 0 ? "present" : "lost",
            "hands",
            hands.ToArray(),
            settings.ActiveImage
        );
    }

    public void Dispose()
    {
        detector.Dispose();
        landmarks.Dispose();
    }
}

public static class HandGestures
{
    public static string Classify(Vector3[] p, HandPoint[] image, float aspect = 1)
    {
        if (p.Length != 21 || image.Length != 21 || p.Any(v => !float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z)))
            return "unknown";
        float Angle(int a, int b, int c)
        {
            var u = p[a] - p[b];
            var v = p[c] - p[b];
            float d = u.Length() * v.Length();
            return d < 1e-8f ? 0 : MathF.Acos(Math.Clamp(Vector3.Dot(u, v) / d, -1, 1)) * 180 / MathF.PI;
        }

        bool Extended(int m, int j, int t) => Angle(m, j, t) > 140 && Vector3.Distance(p[t], p[0]) > Vector3.Distance(p[j], p[0]) * 1.12f;
        bool Folded(int m, int j, int t) => Angle(m, j, t) < 125 && Vector3.Distance(p[t], p[0]) < Vector3.Distance(p[j], p[0]) * 1.15f;
        bool thumb = Angle(2, 3, 4) > 150 && Vector3.Distance(p[4], p[5]) > Vector3.Distance(p[3], p[5]) * 1.15f;
        bool[] open = [Extended(5, 6, 8), Extended(9, 10, 12), Extended(13, 14, 16), Extended(17, 18, 20)];
        bool[] closed = [Folded(5, 6, 8), Folded(9, 10, 12), Folded(13, 14, 16), Folded(17, 18, 20)];
        if (thumb && closed.All(v => v))
        {
            var dx = (image[4].X - image[2].X) * aspect;
            var dy = image[4].Y - image[2].Y;
            if (dy < -.025f && -dy > Math.Abs(dx) * 1.25f)
                return "thumbs_up";
        }

        if (open.All(v => v) && thumb)
            return "open_palm";
        if (closed.All(v => v) && !thumb)
            return "fist";
        if (open[0] && open[1] && closed[2] && closed[3])
            return "victory";
        return "unknown";
    }
}
