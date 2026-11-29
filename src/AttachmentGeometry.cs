using System.Numerics;

namespace ApexCamera;

public sealed record AnchorPose(Vector2 Center, float Size, float Angle);

public sealed record OverlayLayer(string Id, RawFrame Media, Vector2 Center, Vector2 AxisX, Vector2 AxisY);

public static class AttachmentGeometry
{
    public static readonly string[] HandNames = ["wrist", "thumb_cmc", "thumb_mcp", "thumb_ip", "thumb_tip", "index_mcp", "index_pip", "index_dip", "index_tip", "middle_mcp", "middle_pip", "middle_dip", "middle_tip", "ring_mcp", "ring_pip", "ring_dip", "ring_tip", "pinky_mcp", "pinky_pip", "pinky_dip", "pinky_tip"];
    static readonly int[][] HandChains = [[0, 1, 2, 3, 4], [0, 5, 6, 7, 8], [5, 9, 10, 11, 12], [9, 13, 14, 15, 16], [13, 17, 18, 19, 20], [0, 17]];
    static readonly string[] faceAnchors = ["head", "nose_tip", "left_eye", "right_eye", "mouth_center", "chin", .. Enumerable.Range(0, 478).Select(i => "point_" + i), .. PreviewSurface.FaceContours.SelectMany(c => c.Zip(c.Skip(1), (a, b) => $"bone:{a}:{b}")).Distinct()];
    static readonly string[] poseAnchors = ["head", .. PoseInference.Names, .. PreviewSurface.Bones.Select(b => $"bone:{b.Item1}:{b.Item2}")];
    static readonly string[] handAnchors = [.. HandNames, .. HandChains.SelectMany(c => c.Zip(c.Skip(1), (a, b) => $"bone:{a}:{b}"))];

    public static string[] Anchors(string module) => module switch
    {
        "face" => faceAnchors,
        "pose" => poseAnchors,
        "hands" => handAnchors,
        _ => []
    };
    static bool Fresh(double time, RawFrame frame, int hz) => frame.CapturedMs >= time && frame.CapturedMs - time <= Math.Max(500, 2000d / hz);
    static float Angle(Vector2 v) => MathF.Atan2(v.Y, v.X);
    static AnchorPose Bone(Vector2 a, Vector2 b) => new((a + b) / 2, Math.Max(1, Vector2.Distance(a, b)), Angle(b - a));

    public static AnchorPose[] Resolve(MediaAttachment attachment, RawFrame frame, Settings settings, FaceTrackingResult? face, HandTrackingResult? hands, TrackingResult? pose)
    {
        var options = settings.Models.Processing(attachment.Module);
        Vector2 Pixels(float x, float y) => new(x * frame.Width, y * frame.Height);
        if (attachment.Module == "face" && settings.Models.Face && face is { State: "present", Landmarks.Length: 478 } && Fresh(face.CapturedMs, frame, options.Hz))
        {
            Vector2 P(int i) => Pixels(face.Landmarks[i].X, face.Landmarks[i].Y);
            float size = Math.Max(8, Vector2.Distance(P(234), P(454)));
            float angle = Angle(P(263) - P(33));
            var parts = attachment.Anchor.Split(':');
            if (parts.Length == 3 && parts[0] == "bone" && int.TryParse(parts[1], out int a) && int.TryParse(parts[2], out int b) && a is >= 0 and < 478 && b is >= 0 and < 478)
                return [Bone(P(a), P(b))];
            int index = attachment.Anchor switch
            {
                "head" => 10,
                "nose_tip" => 1,
                "left_eye" => 473,
                "right_eye" => 468,
                "mouth_center" => 13,
                "chin" => 152,
                _ => attachment.Anchor.StartsWith("point_") && int.TryParse(attachment.Anchor[6..], out var i) ? i : 1
            };
            return [new(attachment.Anchor == "mouth_center" ? (P(13) + P(14)) / 2 : P(index), size, angle)];
        }

        if (attachment.Module == "hands" && settings.Models.Hands && hands is { State: "present" } && Fresh(hands.CapturedMs, frame, options.Hz))
        {
            var result = new List<AnchorPose>();
            foreach (var hand in hands.Hands.Where(h => h.Landmarks.Length == 21 && h.Confidence >= options.Confidence && (attachment.Side == "any" || h.Side == attachment.Side)))
            {
                Vector2 P(int i) => Pixels(hand.Landmarks[i].X, hand.Landmarks[i].Y);
                var parts = attachment.Anchor.Split(':');
                if (parts.Length == 3 && int.TryParse(parts[1], out int a) && int.TryParse(parts[2], out int b) && a is >= 0 and < 21 && b is >= 0 and < 21)
                {
                    result.Add(Bone(P(a), P(b)));
                    continue;
                }

                int index = Array.IndexOf(HandNames, attachment.Anchor);
                if (index < 0)
                    continue;
                var up = P(9) - P(0);
                var right = new Vector2(-up.Y, up.X);
                result.Add(new(P(index), Math.Max(8, Vector2.Distance(P(5), P(17))), Angle(right)));
            }

            return result.ToArray();
        }

        if (attachment.Module == "pose" && settings.Models.Pose && pose is { State: "present" } && Fresh(pose.CapturedMs, frame, options.Hz))
        {
            var points = pose.Points.Where(p => p.Confidence >= options.Confidence && p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1)
                .ToDictionary(p => p.Name, p => Pixels(p.X, p.Y));
            var parts = attachment.Anchor.Split(':');
            if (parts.Length == 3 && points.TryGetValue(parts[1], out var a) && points.TryGetValue(parts[2], out var b))
                return [Bone(a, b)];
            float size = frame.Width * .12f, angle = 0;
            if (points.TryGetValue("left_shoulder", out var left) && points.TryGetValue("right_shoulder", out var right))
            {
                size = Math.Max(8, Vector2.Distance(left, right) * .45f);
                angle = Angle(left - right);
            }

            if (attachment.Anchor == "head")
            {
                if (!points.TryGetValue("nose", out var nose))
                    return [];
                return [new(nose - new Vector2(-MathF.Sin(angle), MathF.Cos(angle)) * size * .5f, size, angle)];
            }

            if (points.TryGetValue(attachment.Anchor, out var p))
                return [new(p, size, angle)];
        }

        return [];
    }

    public static OverlayLayer Place(MediaAttachment attachment, AnchorPose anchor, RawFrame media, RawFrame frame, ImageOptions image)
    {
        if (!image.Enabled)
            image = new();
        float angle = (attachment.FollowRotation ? anchor.Angle : 0) + attachment.Rotation * MathF.PI / 180;
        var right = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var down = new Vector2(-right.Y, right.X);
        float w = anchor.Size * attachment.Scale, h = w * media.Height / media.Width;
        var offsetRight = new Vector2(MathF.Cos(anchor.Angle), MathF.Sin(anchor.Angle));
        var offsetDown = new Vector2(-offsetRight.Y, offsetRight.X);
        var center = anchor.Center + (offsetRight * attachment.OffsetX + offsetDown * attachment.OffsetY) * anchor.Size;
        var size = image.Rotation is 90 or 270 ? new Vector2(frame.Height, frame.Width) : new Vector2(frame.Width, frame.Height);
        Vector2 ToOutput(Vector2 p) => PoseGeometry.ToOutput(p.X / frame.Width, p.Y / frame.Height, image) * size;
        var outputCenter = ToOutput(center);
        return new(attachment.Id, media, outputCenter, ToOutput(center + right * w) - outputCenter, ToOutput(center + down * h) - outputCenter);
    }
}
