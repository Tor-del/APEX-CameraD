using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ApexCamera;

// RTMPose SimCC, native single-person webcam input. Preprocessing follows
// OpenMMLab's shipped pipeline.json (RGB, affine ROI, 1.25 padding, mean/std).
public sealed class PoseInference : IDisposable
{
    readonly InferenceSession session;
    public static readonly string[] Names = ["nose", "left_eye", "right_eye", "left_ear", "right_ear", "left_shoulder", "right_shoulder", "left_elbow", "right_elbow", "left_wrist", "right_wrist", "left_hip", "right_hip", "left_knee", "right_knee", "left_ankle", "right_ankle"];

    public PoseInference(Func<string, InferenceSession> load) => session = load("pose_rtmpose");

    public Keypoint[] Process(RawFrame f)
    {
        const int w = 192, h = 256;
        float cx = f.Width / 2f, cy = f.Height / 2f, sw = f.Width * 1.25f, sh = f.Height * 1.25f;
        if (sw > sh * w / h)
            sh = sw * h / w;
        else
            sw = sh * w / h;
        float[] mean = [123.675f, 116.28f, 103.53f], std = [58.395f, 57.12f, 57.375f];
        var input = new float[w * h * 3];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = cx + (x - w / 2f) * sw / w, py = cy + (y - h / 2f) * sh / h;
                bool inside = px >= 0 && py >= 0 && px <= f.Width - 1 && py <= f.Height - 1;
                int x0 = Math.Clamp((int)px, 0, f.Width - 1), y0 = Math.Clamp((int)py, 0, f.Height - 1), x1 = Math.Min(x0 + 1, f.Width - 1), y1 = Math.Min(y0 + 1, f.Height - 1);
                float ax = Math.Clamp(px - x0, 0, 1), ay = Math.Clamp(py - y0, 0, 1);
                for (int c = 0; c < 3; c++)
                {
                    float value = inside ? float.Lerp(
                        float.Lerp(f.Bgra[(y0 * f.Width + x0) * 4 + 2 - c], f.Bgra[(y0 * f.Width + x1) * 4 + 2 - c], ax),
                        float.Lerp(f.Bgra[(y1 * f.Width + x0) * 4 + 2 - c], f.Bgra[(y1 * f.Width + x1) * 4 + 2 - c], ax),
                        ay
                    ) : 0;
                    input[c * w * h + y * w + x] = (value - mean[c]) / std[c];
                }
            }

        using var output = session.Run([NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.Single(), new DenseTensor<float>(input, [1, 3, h, w]))]);
        var xs = output.First(o => o.AsTensor<float>().Dimensions[^1] == w * 2).AsTensor<float>().ToArray();
        var ys = output.First(o => o.AsTensor<float>().Dimensions[^1] == h * 2).AsTensor<float>().ToArray();
        if (xs.Length != 17 * w * 2 || ys.Length != 17 * h * 2)
            throw new InvalidOperationException("Unexpected RTMPose output");
        var points = new Keypoint[17];
        for (int i = 0; i < 17; i++)
        {
            int xi = 0, yi = 0;
            for (int x = 1; x < w * 2; x++)
                if (xs[i * w * 2 + x] > xs[i * w * 2 + xi])
                    xi = x;
            for (int y = 1; y < h * 2; y++)
                if (ys[i * h * 2 + y] > ys[i * h * 2 + yi])
                    yi = y;
            float px = (cx + (xi / 2f / w - .5f) * sw) / f.Width, py = (cy + (yi / 2f / h - .5f) * sh) / f.Height;
            float score = Math.Clamp((xs[i * w * 2 + xi] + ys[i * h * 2 + yi]) / 2, 0, 1);
            if (!float.IsFinite(px) || !float.IsFinite(py) || !float.IsFinite(score))
                throw new InvalidOperationException("Non-finite RTMPose landmark");
            if (px < 0 || px > 1 || py < 0 || py > 1)
                score = 0;
            points[i] = new(Names[i], px, py, score);
        }

        return points;
    }

    public void Dispose() => session.Dispose();
}
