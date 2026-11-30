using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ApexCamera;

public sealed record Keypoint(string Name, float X, float Y, float Confidence);

public sealed record TrackingResult(
    int SchemaVersion,
    string SessionId,
    long FrameNumber,
    double CapturedMs,
    DateTimeOffset CapturedUtc,
    double CompletedMs,
    string State,
    string Module,
    Keypoint[] Points,
    ImageOptions OutputTransform
);

public sealed record ModuleStatus(string State, string Device, string? Error = null, string? FallbackReason = null);

public sealed class TrackingEngine : IDisposable
{
    readonly LatestChannel<(RawFrame? Frame, int Epoch)> input = new();
    readonly Func<Settings> settings;
    readonly CancellationTokenSource stop = new();
    readonly Task worker;
    int epoch, workerEpoch = -1;
    InferenceModule<InferenceSession>? segmentation;
    InferenceModule<PoseInference>? pose;
    const string device = "Auto";
    float[]? previous;
    bool present;
    readonly RecognitionEvents recognition = new();
    readonly Dictionary<string, double> lastRuns = [];
    string faceBackend = "", handsBackend = "", poseBackend = "";

    public double SegmentationMs
    {
        get; private set;
    }
    public double PoseMs
    {
        get; private set;
    }

    InferenceModule<FaceInference>? face;

    public double FaceMs
    {
        get; private set;
    }
    public ModuleStatus Face { get; private set; } = new("disabled", "Auto");
    public FaceTrackingResult? LatestFace
    {
        get; private set;
    }

    InferenceModule<HandInference>? hands;

    public ModuleStatus Hands { get; private set; } = new("disabled", "Auto");
    public HandTrackingResult? LatestHands
    {
        get; private set;
    }
    public double HandsMs
    {
        get; private set;
    }
    public string SessionId { get; } = Guid.NewGuid().ToString("N");
    public MaskFrame? Mask
    {
        get; private set;
    }
    public TrackingResult? Latest
    {
        get; private set;
    }
    public ModuleStatus Segmentation { get; private set; } = new("disabled", "Auto");
    public ModuleStatus Pose { get; private set; } = new("disabled", "Auto");

    public event Action<object>? Message;

    public TrackingEngine(Func<Settings> settings)
    {
        this.settings = settings;
        worker = Task.Run(Work);
    }

    public void Submit(RawFrame frame) => input.Put((frame, Volatile.Read(ref epoch)));
    public void Refresh() => input.Put((null, Volatile.Read(ref epoch)));

    public void Clear()
    {
        Interlocked.Increment(ref epoch);
        Mask = null;
        Latest = null;
        LatestFace = null;
        LatestHands = null;
        previous = null;
        if (present)
        {
            present = false;
            Message?.Invoke(new
            {
                type = "presence",
                sessionId = SessionId,
                present = false,
                reason = "capture_stopped",
                completedMs = Clock.Ms
            });
        }
    }

    internal static string ModelPath(string id)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "models");
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
        using (manifest)
        {
            var m = manifest.RootElement.EnumerateArray().First(e => e.GetProperty("id").GetString() == id);
            var file = Path.Combine(root, m.GetProperty("file").GetString()!);
            using var stream = File.OpenRead(file);
            var actual = Convert.ToHexStringLower(SHA256.HashData(stream));
            if (actual != m.GetProperty("sha256").GetString())
                throw new InvalidDataException("Model integrity check failed: " + id);
            return file;
        }
    }

    InferenceSession Load(string id, string provider)
    {
        using var options = new SessionOptions
        {
            EnableMemoryPattern = false,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            IntraOpNumThreads = 2,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
        };
        if (provider == "DirectML")
            options.AppendExecutionProvider_DML(0);
        return new InferenceSession(ModelPath(id), options);
    }

    void Configure(Settings s)
    {
        void ResetBackend(string module, string backend, ref string selected, Action reset)
        {
            if (selected == backend)
                return;
            selected = backend;
            reset();
            recognition.Reset(module);
            lastRuns.Remove(module);
        }

        ResetBackend(
            "face",
            s.Models.Processing("face").Backend,
            ref faceBackend,
            () =>
            {
                face?.Dispose();
                face = null;
                LatestFace = null;
                Face = new("disabled", s.Models.Processing("face").Backend);
            }
        );
        ResetBackend(
            "hands",
            s.Models.Processing("hands").Backend,
            ref handsBackend,
            () =>
            {
                hands?.Dispose();
                hands = null;
                LatestHands = null;
                Hands = new("disabled", s.Models.Processing("hands").Backend);
            }
        );
        ResetBackend(
            "pose",
            s.Models.Processing("pose").Backend,
            ref poseBackend,
            () =>
            {
                pose?.Dispose();
                pose = null;
                Latest = null;
                Pose = new("disabled", s.Models.Processing("pose").Backend);
            }
        );
        if (!s.Models.Face)
        {
            face?.Dispose();
            face = null;
            LatestFace = null;
            Face = new("disabled", faceBackend);
            recognition.Reset("face");
        }
        else if (face == null && Face.State != "error")
        {
            Face = new("loading", device);
            try
            {
                face = new(provider => new FaceInference(id => Load(id, provider)), faceBackend);
                Face = face.Status;
            }
            catch (Exception e)
            {
                Face = new("error", faceBackend == "GPU" ? "DirectML" : faceBackend, e.Message);
            }
        }

        if (!s.Models.Hands)
        {
            hands?.Dispose();
            hands = null;
            LatestHands = null;
            Hands = new("disabled", handsBackend);
            recognition.Reset("hands");
        }
        else if (hands == null && Hands.State != "error")
        {
            Hands = new("loading", device);
            try
            {
                hands = new(provider => new HandInference(id => Load(id, provider)), handsBackend);
                Hands = hands.Status;
            }
            catch (Exception e)
            {
                Hands = new("error", handsBackend == "GPU" ? "DirectML" : handsBackend, e.Message);
            }
        }

        if (!s.NeedsSegmentation)
        {
            segmentation?.Dispose();
            segmentation = null;
            Mask = null;
            previous = null;
            Segmentation = new("disabled", device);
        }
        else if (segmentation == null && Segmentation.State != "error")
        {
            Segmentation = new("loading", device);
            try
            {
                segmentation = new(provider => Load("segmentation", provider));
                Segmentation = segmentation.Status;
            }
            catch (Exception e)
            {
                Segmentation = new("error", device, e.Message);
            }
        }

        if (!s.Models.Pose)
        {
            pose?.Dispose();
            pose = null;
            Latest = null;
            Pose = new("disabled", poseBackend);
            recognition.Reset("pose");
        }
        else if (pose == null && Pose.State != "error")
        {
            Pose = new("loading", device);
            try
            {
                pose = new(provider => new PoseInference(id => Load(id, provider)), poseBackend);
                Pose = pose.Status;
            }
            catch (Exception e)
            {
                Pose = new("error", poseBackend == "GPU" ? "DirectML" : poseBackend, e.Message);
            }
        }
    }

    async Task Work()
    {
        try
        {
            await foreach (var item in input.Read(stop.Token))
            {
                var s = settings();
                Configure(s);
                var frame = item.Frame;
                if (frame == null || item.Epoch != Volatile.Read(ref epoch) || frame.SourceCrop != null && frame.SourceCrop != s.SourceCrop)
                    continue;
                if (workerEpoch != item.Epoch)
                {
                    face?.Value.Reset();
                    recognition.Reset();
                    lastRuns.Clear();
                    workerEpoch = item.Epoch;
                }

                bool Due(string module, int hz)
                {
                    if (lastRuns.TryGetValue(module, out var last) && frame.CapturedMs - last < 1000d / hz)
                        return false;
                    lastRuns[module] = frame.CapturedMs;
                    return true;
                }

                if (face != null && Due("face", s.Models.Processing("face").Hz))
                    try
                    {
                        var begin = Clock.Ms;
                        face.Run(model =>
                        {
                            var result = model.Process(frame, SessionId, s);
                            if (item.Epoch == Volatile.Read(ref epoch) && settings().Models.Face)
                            {
                                LatestFace = result;
                                Message?.Invoke(new
                                {
                                    type = "face",
                                    data = result
                                });
                                EmitRules("face", s, frame, r => RecognitionEvents.Face(r, result));
                            }
                        });
                        FaceMs = Clock.Ms - begin;
                        Face = face.Status;
                    }
                    catch (Exception e)
                    {
                        face.Dispose();
                        face = null;
                        LatestFace = null;
                        Face = new("error", Face.Device, e.Message);
                    }

                if (hands != null && Due("hands", s.Models.Processing("hands").Hz))
                    try
                    {
                        var begin = Clock.Ms;
                        hands.Run(model =>
                        {
                            var result = model.Process(frame, SessionId, s);
                            if (item.Epoch == Volatile.Read(ref epoch) && settings().Models.Hands)
                            {
                                LatestHands = result;
                                Message?.Invoke(new
                                {
                                    type = "hands",
                                    data = result
                                });
                                EmitRules("hands", s, frame, r => RecognitionEvents.Hands(r, result));
                            }
                        });
                        HandsMs = Clock.Ms - begin;
                        Hands = hands.Status;
                    }
                    catch (Exception e)
                    {
                        hands.Dispose();
                        hands = null;
                        LatestHands = null;
                        Hands = new("error", Hands.Device, e.Message);
                    }

                if (segmentation != null && Due("segmentation", 15))
                    try
                    {
                        var begin = Clock.Ms;
                        segmentation.Run(_ => Segment(frame, s, item.Epoch));
                        SegmentationMs = Clock.Ms - begin;
                        Segmentation = segmentation.Status;
                    }
                    catch (Exception e)
                    {
                        segmentation.Dispose();
                        segmentation = null;
                        Mask = null;
                        previous = null;
                        Segmentation = new("error", Segmentation.Device, e.Message);
                    }

                if (pose != null && Due("pose", s.Models.Processing("pose").Hz))
                    try
                    {
                        var begin = Clock.Ms;
                        pose.Run(_ => EstimatePose(frame, s, item.Epoch));
                        PoseMs = Clock.Ms - begin;
                        Pose = pose.Status;
                    }
                    catch (Exception e)
                    {
                        pose.Dispose();
                        pose = null;
                        Latest = null;
                        Pose = new("error", Pose.Device, e.Message);
                    }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    // Models consume unstylized, unmirrored source frames. NCHW float and NHWC integer inputs are supported explicitly.
    static NamedOnnxValue Input(InferenceSession session, RawFrame f)
    {
        var info = session.InputMetadata.First();
        var dims = info.Value.Dimensions;
        bool nchw = dims.Length == 4 && dims[1] == 3;
        int h = nchw ? dims[2] : dims[1], w = nchw ? dims[3] : dims[2];
        if (h <= 0 || w <= 0 || dims.Length != 4)
            throw new InvalidDataException("Unsupported model input shape");
        var shape = nchw ? new[] {
            1,
            3,
            h,
            w
        } : new[] {
            1,
            h,
            w,
            3
        };
        var data = new float[w * h * 3];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // Bilinear resize; RGB values remain 0..255 until conversion for the model type.
                float sx = (x + .5f) * f.Width / w - .5f, sy = (y + .5f) * f.Height / h - .5f;
                int x0 = Math.Clamp((int)Math.Floor(sx), 0, f.Width - 1), y0 = Math.Clamp((int)Math.Floor(sy), 0, f.Height - 1), x1 = Math.Min(x0 + 1, f.Width - 1), y1 = Math.Min(y0 + 1, f.Height - 1);
                float ax = Math.Clamp(sx - x0, 0, 1), ay = Math.Clamp(sy - y0, 0, 1);
                for (int c = 0; c < 3; c++)
                {
                    float top = float.Lerp(f.Bgra[(y0 * f.Width + x0) * 4 + 2 - c], f.Bgra[(y0 * f.Width + x1) * 4 + 2 - c], ax);
                    float bottom = float.Lerp(f.Bgra[(y1 * f.Width + x0) * 4 + 2 - c], f.Bgra[(y1 * f.Width + x1) * 4 + 2 - c], ax);
                    data[nchw ? c * w * h + y * w + x : (y * w + x) * 3 + c] = float.Lerp(top, bottom, ay);
                }
            }

        if (info.Value.ElementType == typeof(int))
            return NamedOnnxValue.CreateFromTensor(info.Key, new DenseTensor<int>(data.Select(v => (int)v).ToArray(), shape));
        if (info.Value.ElementType == typeof(byte))
            return NamedOnnxValue.CreateFromTensor(info.Key, new DenseTensor<byte>(data.Select(v => (byte)v).ToArray(), shape));
        if (info.Value.ElementType != typeof(float))
            throw new InvalidDataException("Unsupported model tensor type");
        // Selfie Segmenter consumes RGB 0..1; face/hands/pose have dedicated preprocessing.
        if (nchw || w == 256)
            for (int i = 0; i < data.Length; i++)
                data[i] /= 255;
        return NamedOnnxValue.CreateFromTensor(info.Key, new DenseTensor<float>(data, shape));
    }

    void Segment(RawFrame f, Settings s, int processingEpoch)
    {
        using var results = segmentation!.Value.Run([Input(segmentation.Value, f)]);
        var tensor = results.First().AsTensor<float>();
        var shape = tensor.Dimensions.ToArray();
        int h, w;
        if (shape.Length == 4 && shape[1] == 1)
        {
            h = shape[2];
            w = shape[3];
        }
        else if (shape.Length == 4 && shape[3] == 1)
        {
            h = shape[1];
            w = shape[2];
        }
        else if (shape.Length == 3)
        {
            h = shape[1];
            w = shape[2];
        }
        else
            throw new InvalidDataException("Unexpected segmentation output");
        var values = tensor.ToArray();
        if (values.Length != w * h)
            throw new InvalidDataException("Mask shape mismatch");
        bool retainSource = s.Obs.AwayEnabled && s.Obs.UsesEmptyCameraFrame;
        bool? sourceHasForeground = retainSource ? EmptyFrameCapture.HasForeground(values, w, h) : null;
        if (previous?.Length == values.Length && Mask != null && f.CapturedMs - Mask.CapturedMs < s.Background.MaxMaskAge)
            for (int i = 0; i < values.Length; i++)
                values[i] = float.Lerp(values[i], previous[i], s.Background.Smoothing);
        if (processingEpoch != Volatile.Read(ref epoch) || !settings().NeedsSegmentation)
            return;
        previous = values;
        Mask = new(f.Number, f.CapturedMs, w, h, values)
        {
            SourceFrame = retainSource ? f : null,
            SourceHasForeground = sourceHasForeground
        };
    }

    void EstimatePose(RawFrame f, Settings s, int processingEpoch)
    {
        var points = pose!.Value.Process(f);
        if (processingEpoch != Volatile.Read(ref epoch) || !settings().Models.Pose)
            return;
        var threshold = s.Models.Processing("pose").Confidence;
        bool detected = points.Take(11).Count(p => p.Confidence >= threshold) >= 3 && points.Any(p => p.Name.EndsWith("_shoulder") && p.Confidence >= threshold);
        Latest = new(1, SessionId, f.Number, f.CapturedMs, f.CapturedUtc, Clock.Ms, detected ? "present" : "lost", "pose", points, s.ActiveImage);
        Message?.Invoke(new
        {
            type = "tracking",
            data = Latest
        });
        EmitRules("pose", s, f, r => RecognitionEvents.Pose(r, Latest));
        if (detected != present)
        {
            present = detected;
            Message?.Invoke(new
            {
                type = "presence",
                sessionId = SessionId,
                frameNumber = f.Number,
                capturedMs = f.CapturedMs,
                present
            });
        }
    }

    void EmitRules(string module, Settings s, RawFrame frame, Func<RecognitionRule, RecognitionMatch> match)
    {
        foreach (var value in recognition.Evaluate(module, s.RecognitionRules, frame, SessionId, match, Math.Max(500, 2000d / s.Models.Processing(module).Hz)))
            Message?.Invoke(value);
    }

    public void Dispose()
    {
        stop.Cancel();
        input.Complete();
        try
        {
            worker.GetAwaiter().GetResult();
        }
        catch
        {
        }

        face?.Dispose();
        hands?.Dispose();
        segmentation?.Dispose();
        pose?.Dispose();
        stop.Dispose();
    }
}
