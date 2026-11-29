using System.Numerics;
using System.Windows;
using System.Windows.Media;

namespace ApexCamera;

public static class PoseGeometry
{
    public static Vector2 ToOutput(float x, float y, ImageOptions image)
    {
        if (!image.Enabled)
            image = new();
        var p = new Vector2(x - .5f - image.CropX * (.5f - .5f / image.Zoom), y - .5f - image.CropY * (.5f - .5f / image.Zoom));
        if (image.Mirror)
            p.X = -p.X;
        p = image.Rotation switch
        {
            90 => new(-p.Y, p.X),
            180 => -p,
            270 => new(p.Y, -p.X),
            _ => p
        };
        return p * image.Zoom + new Vector2(.5f);
    }

    public static bool ArmRaised(TrackingResult? result, string side, float threshold) => result?.State == "present" && result.Points.FirstOrDefault(p => p.Name == side + "_wrist") is { } w && result.Points.FirstOrDefault(p => p.Name == side + "_shoulder") is { } s && w.Confidence >= threshold && s.Confidence >= threshold && w.Y < s.Y - .05f;
}

// Diagnostics are drawn only on the UI surface, never into the processed video / OBS stream.
public sealed class PreviewSurface : FrameworkElement
{
    public ImageSource? Frame
    {
        get; set;
    }
    public TrackingResult? Pose
    {
        get; set;
    }
    public FaceTrackingResult? Face
    {
        get; set;
    }
    public HandTrackingResult? Hands
    {
        get; set;
    }
    public Settings Options { get; set; } = new();

    public static readonly int[][] FaceContours = [[10, 338, 297, 332, 284, 251, 389, 356, 454, 323, 361, 288, 397, 365, 379, 378, 400, 377, 152, 148, 176, 149, 150, 136, 172, 58, 132, 93, 234, 127, 162, 21, 54, 103, 67, 109, 10], [33, 7, 163, 144, 145, 153, 154, 155, 133, 173, 157, 158, 159, 160, 161, 246, 33], [263, 249, 390, 373, 374, 380, 381, 382, 362, 398, 384, 385, 386, 387, 388, 466, 263], [61, 146, 91, 181, 84, 17, 314, 405, 321, 375, 291, 409, 270, 269, 267, 0, 37, 39, 40, 185, 61], [78, 95, 88, 178, 87, 14, 317, 402, 318, 324, 308, 415, 310, 311, 312, 13, 82, 81, 80, 191, 78], [70, 63, 105, 66, 107], [46, 53, 52, 65, 55], [300, 293, 334, 296, 336], [276, 283, 282, 295, 285], [168, 6, 197, 195, 5, 4, 1, 2], [98, 97, 2, 326, 327], [469, 470, 471, 472, 469], [474, 475, 476, 477, 474]];

    public Action? DoubleClicked
    {
        get; set;
    }

    public static readonly (string, string)[] Bones = [("nose", "left_eye"), ("nose", "right_eye"), ("left_eye", "left_ear"), ("right_eye", "right_ear"), ("left_ear", "left_shoulder"), ("right_ear", "right_shoulder"), ("left_shoulder", "right_shoulder"), ("left_shoulder", "left_elbow"), ("left_elbow", "left_wrist"), ("right_shoulder", "right_elbow"), ("right_elbow", "right_wrist"), ("left_shoulder", "left_hip"), ("right_shoulder", "right_hip"), ("left_hip", "right_hip"), ("left_hip", "left_knee"), ("left_knee", "left_ankle"), ("right_hip", "right_knee"), ("right_knee", "right_ankle")];
    static readonly DrawingBrush checker = Checker();

    static DrawingBrush Checker()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(42, 42, 42)), null, new RectangleGeometry(new Rect(0, 0, 20, 20))));
        foreach (var r in new[] {
            new Rect(0, 0, 10, 10),
            new Rect(10, 10, 10, 10)
        }

        )
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(57, 57, 57)), null, new RectangleGeometry(r)));
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 20, 20)
        };
        brush.Freeze();
        return brush;
    }

    public PreviewSurface()
    {
        ClipToBounds = true;
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
                DoubleClicked?.Invoke();
        };
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(RenderSize);
        dc.PushClip(new RectangleGeometry(bounds, 7, 7));
        dc.DrawRectangle(checker, null, bounds);
        if (Frame is { } frame)
        {
            var scale = Math.Min(ActualWidth / frame.Width, ActualHeight / frame.Height);
            var rect = new Rect((ActualWidth - frame.Width * scale) / 2, (ActualHeight - frame.Height * scale) / 2, frame.Width * scale, frame.Height * scale);
            dc.DrawImage(frame, rect);
            if (Options.Ui.ShowSkeleton && Options.Models.Pose && Pose is { } pose && pose.State == "present" && Clock.Ms - pose.CapturedMs < 500)
            {
                var points = pose.Points.Where(p => p.Confidence >= Options.Models.Processing("pose").Confidence && float.IsFinite(p.X) && float.IsFinite(p.Y))
                    .ToDictionary(p => p.Name, p => PoseGeometry.ToOutput(p.X, p.Y, Options.Image));
                Point At(Vector2 p) => new(rect.Left + p.X * rect.Width, rect.Top + p.Y * rect.Height);
                dc.PushClip(new RectangleGeometry(rect));
                foreach (var (a, b) in Bones)
                    if (points.TryGetValue(a, out var p) && points.TryGetValue(b, out var q))
                    {
                        var pen = new Pen(a.StartsWith("right") ? Brushes.Orange : Brushes.DeepSkyBlue, Math.Max(1.5, rect.Width / 350));
                        dc.DrawLine(pen, At(p), At(q));
                    }

                foreach (var p in points.Values)
                    dc.DrawEllipse(Brushes.White, new Pen(Brushes.DeepSkyBlue, 1), At(p), Math.Max(2, rect.Width / 200), Math.Max(2, rect.Width / 200));
                dc.Pop();
            }

            if (Options.Models.Hands && Options.Ui.ShowHandLandmarks && Hands is { State: "present" } hands && Clock.Ms - hands.CapturedMs < 500)
            {
                dc.PushClip(new RectangleGeometry(rect));
                foreach (var hand in hands.Hands)
                {
                    Point At(int i)
                    {
                        var p = hand.Landmarks[i];
                        var uv = PoseGeometry.ToOutput(p.X, p.Y, Options.Image);
                        return new(rect.Left + uv.X * rect.Width, rect.Top + uv.Y * rect.Height);
                    }

                    var pen = new Pen(hand.Side == "right" ? Brushes.Orange : Brushes.SpringGreen, Math.Max(1.2, rect.Width / 400));
                    foreach (var chain in new int[][] {
                    [0, 1, 2, 3, 4],
                    [0, 5, 6, 7, 8],
                    [5, 9, 10, 11, 12],
                    [9, 13, 14, 15, 16],
                    [13, 17, 18, 19, 20],
                    [0, 17]
                    }

                    )
                        for (int i = 1; i < chain.Length; i++)
                            dc.DrawLine(pen, At(chain[i - 1]), At(chain[i]));
                    for (int i = 0; i < 21; i++)
                        dc.DrawEllipse(Brushes.White, pen, At(i), Math.Max(1.5, rect.Width / 300), Math.Max(1.5, rect.Width / 300));
                }

                dc.Pop();
            }

            if (Options.Ui.ShowFaceLandmarks && Options.Models.Face && Face is { State: "present", Landmarks.Length: 478 } face && Clock.Ms - face.CapturedMs < 500)
            {
                Point At(int index)
                {
                    var p = face.Landmarks[index];
                    var uv = PoseGeometry.ToOutput(p.X, p.Y, Options.Image);
                    return new(rect.Left + uv.X * rect.Width, rect.Top + uv.Y * rect.Height);
                }

                dc.PushClip(new RectangleGeometry(rect));
                for (int c = 0; c < FaceContours.Length; c++)
                {
                    var pen = new Pen(c == 0 ? Brushes.MediumSpringGreen : c is 3 or 4 ? Brushes.HotPink : Brushes.DeepSkyBlue, Math.Max(1, rect.Width / 500));
                    var contour = FaceContours[c];
                    for (int i = 1; i < contour.Length; i++)
                        dc.DrawLine(pen, At(contour[i - 1]), At(contour[i]));
                }

                foreach (var index in new[] {
                    1,
                    468,
                    473,
                    13,
                    14
                }

                )
                    dc.DrawEllipse(Brushes.White, null, At(index), Math.Max(1.5, rect.Width / 400), Math.Max(1.5, rect.Width / 400));
                dc.Pop();
            }
        }

        dc.Pop();
    }

    public void Refresh() => InvalidateVisual();
}
