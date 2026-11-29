using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Numerics;

namespace ApexCamera;

public sealed record FacePoint(int Index, float X, float Y, float Z);

public sealed record FaceFeature(string Name, float X, float Y);

public sealed record FaceBounds(float X, float Y, float Width, float Height);

public sealed record FaceMeasurements(float RollDegrees, float LeftEyeOpenRatio, float RightEyeOpenRatio, float MouthOpenRatio, float SmileScore = 0);

public sealed record FaceTrackingResult(
    int SchemaVersion,
    string SessionId,
    long FrameNumber,
    double CapturedMs,
    DateTimeOffset CapturedUtc,
    double CompletedMs,
    string State,
    string Module,
    float Confidence,
    FaceBounds? Bounds,
    FacePoint[] Landmarks,
    FaceFeature[] Features,
    FaceMeasurements? Measurements,
    ImageOptions OutputTransform
);

// Native adaptation of MediaPipe's two-stage face pipeline. No web engine or cloud requests.
public sealed class FaceInference : IDisposable
{
    readonly InferenceSession detector, mesh;
    readonly string detectorInput, meshInput;
    FaceTrackingResult? previous;
    static readonly Vector2[] Anchors = CreateAnchors();

    sealed record Detection(Vector2 Center, Vector2 Size, Vector2 EyeA, Vector2 EyeB, float Score);

    public FaceInference(Func<string, InferenceSession> load)
    {
        detector = load("face_detector");
        try
        {
            mesh = load("face_landmarks");
        }
        catch
        {
            detector.Dispose();
            throw;
        }

        detectorInput = detector.InputMetadata.Keys.Single();
        meshInput = mesh.InputMetadata.Keys.Single();
    }

    static Vector2[] CreateAnchors()
    {
        var points = new List<Vector2>(896);
        foreach (var (stride, count) in new[] {
            (8, 2),
            (16, 6)
        }

        )
        {
            int cells = 128 / stride;
            for (int y = 0; y < cells; y++)
                for (int x = 0; x < cells; x++)
                    for (int n = 0; n < count; n++)
                        points.Add(new((x + .5f) / cells, (y + .5f) / cells));
        }

        return points.ToArray();
    }

    static float Sigmoid(float v) => 1 / (1 + MathF.Exp(-Math.Clamp(v, -80, 80)));

    static float Iou(Detection a, Detection b)
    {
        var amin = a.Center - a.Size / 2;
        var bmin = b.Center - b.Size / 2;
        var amax = a.Center + a.Size / 2;
        var bmax = b.Center + b.Size / 2;
        var size = Vector2.Max(Vector2.Zero, Vector2.Min(amax, bmax) - Vector2.Max(amin, bmin));
        float area = size.X * size.Y;
        return area / Math.Max(.000001f, a.Size.X * a.Size.Y + b.Size.X * b.Size.Y - area);
    }

    static void Rgb(RawFrame f, float px, float py, Span<float> output, float scale, float bias)
    {
        if (px < 0 || py < 0 || px > f.Width - 1 || py > f.Height - 1)
        {
            output.Fill(bias);
            return;
        }

        int x = (int)px, y = (int)py, x1 = Math.Min(x + 1, f.Width - 1), y1 = Math.Min(y + 1, f.Height - 1);
        float ax = px - x, ay = py - y;
        for (int c = 0; c < 3; c++)
        {
            float top = float.Lerp(f.Bgra[(y * f.Width + x) * 4 + 2 - c], f.Bgra[(y * f.Width + x1) * 4 + 2 - c], ax);
            float bottom = float.Lerp(f.Bgra[(y1 * f.Width + x) * 4 + 2 - c], f.Bgra[(y1 * f.Width + x1) * 4 + 2 - c], ax);
            output[c] = float.Lerp(top, bottom, ay) * scale + bias;
        }
    }

    Detection? Detect(RawFrame frame, float threshold)
    {
        float scale = Math.Min(128f / frame.Width, 128f / frame.Height), padX = (128 - frame.Width * scale) / 2, padY = (128 - frame.Height * scale) / 2;
        var data = new float[128 * 128 * 3];
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
                Rgb(frame, (x + .5f - padX) / scale - .5f, (y + .5f - padY) / scale - .5f, data.AsSpan((y * 128 + x) * 3, 3), 1 / 127.5f, -1);
        using var results = detector.Run([NamedOnnxValue.CreateFromTensor(detectorInput, new DenseTensor<float>(data, [1, 128, 128, 3]))]);
        var boxes = results.First(r => r.Name == "regressors").AsTensor<float>().ToArray();
        var scores = results.First(r => r.Name == "classificators").AsTensor<float>().ToArray();
        if (boxes.Length != 896 * 16 || scores.Length != 896)
            throw new InvalidOperationException("Unsupported BlazeFace output shape");
        var candidates = new List<Detection>();
        Vector2 FromInput(float x, float y) => new((x - padX) / scale, (y - padY) / scale);
        for (int i = 0; i < 896; i++)
        {
            float score = Sigmoid(scores[i]);
            if (score < threshold)
                continue;
            int b = i * 16;
            var anchor = Anchors[i] * 128;
            var center = FromInput(boxes[b] + anchor.X, boxes[b + 1] + anchor.Y);
            var size = new Vector2(boxes[b + 2], boxes[b + 3]) / scale;
            if (size.X < 8 || size.Y < 8)
                continue;
            candidates.Add(new(
                    center,
                    size,
                    FromInput(boxes[b + 4] + anchor.X, boxes[b + 5] + anchor.Y),
                    FromInput(boxes[b + 6] + anchor.X, boxes[b + 7] + anchor.Y),
                    score
                ));
        }

        if (candidates.Count == 0)
            return null;
        var best = candidates.MaxBy(d => d.Score)!;
        var cluster = candidates.Where(d => Iou(best, d) > .3f).ToArray();
        float sum = cluster.Sum(d => d.Score);
        Vector2 Average(Func<Detection, Vector2> get) => cluster.Aggregate(Vector2.Zero, (a, d) => a + get(d) * d.Score) / sum;
        return new(Average(d => d.Center), Average(d => d.Size), Average(d => d.EyeA), Average(d => d.EyeB), best.Score);
    }

    public FaceTrackingResult Process(RawFrame frame, string session, Settings settings)
    {
        FaceTrackingResult Lost()
        {
            previous = null;
            return new(1, session, frame.Number, frame.CapturedMs, frame.CapturedUtc, Clock.Ms, "lost", "face", 0, null, [], [], null, settings.ActiveImage);
        }

        var detection = Detect(frame, settings.Models.Processing("face").Confidence);
        if (detection == null)
            return Lost();
        var eyes = detection.EyeB - detection.EyeA;
        if (eyes.X < 0)
            eyes = -eyes;
        float angle = MathF.Atan2(eyes.Y, eyes.X), cos = MathF.Cos(angle), sin = MathF.Sin(angle), side = Math.Max(detection.Size.X, detection.Size.Y) * 1.5f;
        Vector2 ToSource(float x, float y)
        {
            var p = new Vector2(x - .5f, y - .5f) * side;
            return detection.Center + new Vector2(cos * p.X - sin * p.Y, sin * p.X + cos * p.Y);
        }

        var data = new float[256 * 256 * 3];
        for (int y = 0; y < 256; y++)
            for (int x = 0; x < 256; x++)
            {
                var p = ToSource((x + .5f) / 256, (y + .5f) / 256);
                Rgb(frame, p.X - .5f, p.Y - .5f, data.AsSpan((y * 256 + x) * 3, 3), 1 / 255f, 0);
            }

        using var outputs = mesh.Run([NamedOnnxValue.CreateFromTensor(meshInput, new DenseTensor<float>(data, [1, 256, 256, 3]))]);
        var coords = outputs.First(r => r.Name == "Identity").AsTensor<float>().ToArray();
        var presence = Sigmoid(outputs.First(r => r.Name == "Identity_1").AsTensor<float>().First());
        if (coords.Length != 478 * 3)
            throw new InvalidOperationException("Expected 478 face landmarks");
        if (presence < settings.Models.Processing("face").Confidence || coords.Any(v => !float.IsFinite(v)))
            return Lost();
        var points = new FacePoint[478];
        for (int i = 0; i < 478; i++)
        {
            var p = ToSource(coords[i * 3] / 256, coords[i * 3 + 1] / 256);
            points[i] = new(i, p.X / frame.Width, p.Y / frame.Height, coords[i * 3 + 2] / 256 * side / frame.Width);
        }

        if (previous is { } old && old.Landmarks.Length == 478 && frame.CapturedMs - old.CapturedMs is > 0 and < 250)
        {
            var center = old.Bounds is { } b ? new Vector2(b.X + b.Width / 2, b.Y + b.Height / 2) : Vector2.Zero;
            if (Vector2.Distance(center, new(detection.Center.X / frame.Width, detection.Center.Y / frame.Height)) < .2f)
                for (int i = 0; i < points.Length; i++)
                {
                    var a = points[i];
                    var p = old.Landmarks[i];
                    points[i] = a with
                    {
                        X = float.Lerp(a.X, p.X, settings.Models.FaceSmoothing),
                        Y = float.Lerp(a.Y, p.Y, settings.Models.FaceSmoothing),
                        Z = float.Lerp(a.Z, p.Z, settings.Models.FaceSmoothing)
                    };
                }
        }

        Vector2 Point(int index) => new(points[index].X, points[index].Y);
        Vector2 Pixels(int index) => Point(index) * new Vector2(frame.Width, frame.Height);
        var features = new List<FaceFeature>();
        void Feature(string name, int a, int? b = null)
        {
            var p = b == null ? Point(a) : (Point(a) + Point(b.Value)) / 2;
            features.Add(new(name, p.X, p.Y));
        }

        Feature("nose_tip", 1);
        Feature("left_eye_center", 362, 263);
        Feature("right_eye_center", 33, 133);
        Feature("left_iris", 473);
        Feature("right_iris", 468);
        Feature("upper_lip", 13);
        Feature("lower_lip", 14);
        Feature("mouth_left", 291);
        Feature("mouth_right", 61);
        Feature("mouth_center", 13, 14);
        float Ratio(int a, int b, int c, int d) => Math.Clamp(Vector2.Distance(Pixels(a), Pixels(b)) / Math.Max(1, Vector2.Distance(Pixels(c), Pixels(d))), 0, 1);
        float Smile()
        {
            var left = (Pixels(362) + Pixels(263)) / 2;
            var right = (Pixels(33) + Pixels(133)) / 2;
            var axis = left - right;
            if (axis.Length() < 1)
                return 0;
            var down = new Vector2(-axis.Y, axis.X) / axis.Length();
            float mouthWidth = Vector2.Distance(Pixels(61), Pixels(291));
            float lift = Vector2.Dot((Pixels(13) + Pixels(14) - Pixels(61) - Pixels(291)) / 2, down) / Math.Max(1, mouthWidth);
            return Math.Clamp((mouthWidth / axis.Length() - .55f) * 1.4f + lift * 2, 0, 1);
        }

        var eyeLine = (Pixels(362) + Pixels(263) - Pixels(33) - Pixels(133)) / 2;
        var measurements = new FaceMeasurements(MathF.Atan2(eyeLine.Y, eyeLine.X) * 180 / MathF.PI, Ratio(386, 374, 362, 263), Ratio(159, 145, 33, 133), Ratio(13, 14, 61, 291), Smile());
        var bounds = new FaceBounds(
            (detection.Center.X - detection.Size.X / 2) / frame.Width,
            (detection.Center.Y - detection.Size.Y / 2) / frame.Height,
            detection.Size.X / frame.Width,
            detection.Size.Y / frame.Height
        );
        return previous = new(
            1,
            session,
            frame.Number,
            frame.CapturedMs,
            frame.CapturedUtc,
            Clock.Ms,
            "present",
            "face",
            Math.Min(detection.Score, presence),
            bounds,
            points,
            features.ToArray(),
            measurements,
            settings.ActiveImage
        );
    }

    public void Reset() => previous = null;

    public void Dispose()
    {
        detector.Dispose();
        mesh.Dispose();
    }
}
