using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexCamera;
using Microsoft.ML.OnnxRuntime;
using Vortice.DXGI;

namespace InferenceBenchmark;

internal static class Program
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    // Reuse the application's exact segmentation preprocessing without changing its public API.
    static readonly Func<InferenceSession, RawFrame, NamedOnnxValue> SegmentInput =
        typeof(TrackingEngine).GetMethod("Input", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<InferenceSession, RawFrame, NamedOnnxValue>>();

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 0 || args.Contains("--help"))
        {
            Console.WriteLine("InferenceBenchmark <CPU|DirectML|CUDA|CUDA-NHWC> <repo-root> <output.json> [samples=100] [warmup=20] [device=0] [profile=false]");
            return 0;
        }
        string output = args.Length > 2 ? Path.GetFullPath(args[2]) : "benchmark-error.json";
        try
        {
            string provider = args[0];
            var startedUtc = DateTimeOffset.UtcNow;
            if (provider is not ("CPU" or "DirectML" or "CUDA" or "CUDA-NHWC") || args.Length < 3)
                throw new ArgumentException("Expected provider, repository root and output path. See --help.");
            int samples = args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 100;
            int warmup = args.Length > 4 ? int.Parse(args[4], CultureInfo.InvariantCulture) : 20;
            int device = args.Length > 5 ? int.Parse(args[5], CultureInfo.InvariantCulture) : 0;
            bool profile = args.Length > 6 && bool.Parse(args[6]);
            if (samples < 1 || warmup < 1 || device < 0)
                throw new ArgumentOutOfRangeException(nameof(args));
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            var root = Path.GetFullPath(args[1]);
            var manifest = JsonSerializer.Deserialize<Model[]>(File.ReadAllText(Path.Combine(root, "models/manifest.json")),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var models = manifest.ToDictionary(m => m.Id);
            foreach (var m in models.Values)
            {
                using var stream = File.OpenRead(Path.Combine(root, "models", m.File));
                if (!Convert.ToHexStringLower(SHA256.HashData(stream)).Equals(m.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Model integrity check failed: " + m.Id);
            }
            var available = OrtEnv.Instance().GetAvailableProviders();
            string expected = provider switch { "CPU" => "CPUExecutionProvider", "DirectML" => "DmlExecutionProvider", _ => "CUDAExecutionProvider" };
            if (!available.Contains(expected))
                throw new InvalidOperationException($"{expected} unavailable; runtime contains: {string.Join(", ", available)}");
            var cases = new List<CaseResult>();
            var specs = new (string Module, string Fixture, int Expected)[]
            {
                ("face", "astronaut.png", 478),
                ("hands", "thumb_up.jpg", 1),
                ("hands", "right_hands.jpg", 2),
                ("hands", "fist.jpg", 1),
                ("hands", "victory.jpg", 1),
                ("hands", "pointing_up.jpg", 1),
                ("pose", "pose.jpg", 17),
                ("segmentation", "astronaut.png", -1)
            };
            foreach (var spec in specs)
            {
                string id = spec.Module + "/" + spec.Fixture;
                Console.WriteLine($"{provider}: {id}{(profile ? " (profile; not timed)" : "")}");
                var frame = ReadFrame(Path.Combine(root, "tests/Fixtures", spec.Fixture));
                var sessions = new List<(string Id, InferenceSession Session)>();
                var profilePaths = new List<string>();
                InferenceSession Load(string modelId)
                {
                    using var options = new SessionOptions
                    {
                        EnableMemoryPattern = false,
                        ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                        IntraOpNumThreads = 2,
                        GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                        ProfileOutputPathPrefix = Path.Combine(Path.GetDirectoryName(output)!,
                            $"profile-{provider}-{spec.Module}-{Path.GetFileNameWithoutExtension(spec.Fixture)}-{modelId}"),
                        EnableProfiling = profile
                    };
                    // Match the app's options; keep provider defaults (including CUDA precision) visible in results.
                    if (provider == "DirectML")
                        options.AppendExecutionProvider_DML(device);
                    else if (provider == "CUDA")
                        options.AppendExecutionProvider_CUDA(device);
                    else if (provider == "CUDA-NHWC")
                    {
                        using var cudaOptions = new OrtCUDAProviderOptions();
                        cudaOptions.UpdateOptions(new Dictionary<string, string>
                        {
                            ["device_id"] = device.ToString(CultureInfo.InvariantCulture),
                            ["prefer_nhwc"] = "1"
                        });
                        options.AppendExecutionProvider_CUDA(cudaOptions);
                    }
                    var session = new InferenceSession(Path.Combine(root, "models", models[modelId].File), options);
                    sessions.Add((modelId, session));
                    return session;
                }
                try
                {
                    long start = Stopwatch.GetTimestamp();
                    using var pipeline = new Pipeline(spec.Module, Load);
                    double loadMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    start = Stopwatch.GetTimestamp();
                    pipeline.Run(frame);
                    double firstMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    for (int i = 0; i < warmup; i++)
                        pipeline.Run(frame);
                    // Validate before timing so an empty detection cannot masquerade as a fast full pipeline.
                    var snapshot = pipeline.Run(frame, snapshot: true)!;
                    if (spec.Expected >= 0 && snapshot.Count != spec.Expected)
                        throw new InvalidDataException($"Expected {spec.Expected} detections/points, got {snapshot.Count} ({snapshot.Semantics}).");
                    if (snapshot.Values.Length == 0 || snapshot.Values.Any(v => !double.IsFinite(v)))
                        throw new InvalidDataException("Empty or non-finite pipeline result.");
                    var times = new List<double>();
                    long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
                    TimeSpan cpuStart = Process.GetCurrentProcess().TotalProcessorTime;
                    long wallStart = Stopwatch.GetTimestamp();
                    if (!profile)
                        for (int i = 0; i < samples; i++)
                        {
                            start = Stopwatch.GetTimestamp();
                            pipeline.Run(frame);
                            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                        }
                    double wallMs = Stopwatch.GetElapsedTime(wallStart).TotalMilliseconds;
                    double processCpuMs = (Process.GetCurrentProcess().TotalProcessorTime - cpuStart).TotalMilliseconds;
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
                    var placement = new List<Placement>();
                    if (profile)
                        foreach (var (modelId, session) in sessions)
                        {
                            string path = session.EndProfiling();
                            profilePaths.Add(path);
                            var assignment = ReadPlacement(modelId, path);
                            if (provider != "CPU" && !assignment.UniqueNodesByProvider.ContainsKey(expected))
                                throw new InvalidDataException($"No {expected} nodes executed in {modelId}.");
                            placement.Add(assignment);
                        }
                    cases.Add(new(id, spec.Module, spec.Fixture, frame.Width, frame.Height,
                        loadMs, firstMs, times.ToArray(), profile ? null : Summarize(times),
                        profile ? null : (double)allocated / samples, profile ? null : processCpuMs / samples,
                        profile ? null : 100 * processCpuMs / Math.Max(.001, wallMs),
                        Process.GetCurrentProcess().PrivateMemorySize64, Process.GetCurrentProcess().WorkingSet64,
                        snapshot, placement.ToArray(), profilePaths.ToArray(), null));
                    if (!profile)
                        Console.WriteLine($"  median {Summarize(times).MedianMs:F3} ms; p95 {Summarize(times).P95Ms:F3} ms; {snapshot.Semantics}");
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"  FAILED: {e.Message}");
                    cases.Add(new(id, spec.Module, spec.Fixture, frame.Width, frame.Height, 0, 0, [], null,
                        null, null, null, 0, 0, null, [], [], e.ToString()));
                }
                finally
                {
                    // Safe also after partially constructed two-stage pipelines; ORT Dispose is idempotent.
                    foreach (var (_, session) in sessions)
                        session.Dispose();
                }
            }
            var report = new
            {
                SchemaVersion = 1, Provider = provider, Device = device, ProfileOnly = profile,
                StartedUtc = startedUtc, CompletedUtc = DateTimeOffset.UtcNow, Runtime = RuntimeInformation.FrameworkDescription,
                OS = RuntimeInformation.OSDescription, Cpu = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),
                LogicalProcessors = Environment.ProcessorCount, AvailableProviders = available,
                DirectMlAdapter = provider == "DirectML" ? DirectMlAdapter(device) : null,
                OrtAssembly = typeof(InferenceSession).Assembly.GetName().Version?.ToString(),
                NativeOrtVersion = OrtEnv.Instance().GetVersionString(),
                AppSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(FaceInference).Assembly.Location))),
                Samples = samples, Warmup = warmup, Models = manifest,
                CudaOptions = provider == "CUDA-NHWC" ? new Dictionary<string, string> { ["prefer_nhwc"] = "1" } : new(),
                Fixtures = specs.Select(s => s.Fixture).Distinct().Select(name => new
                {
                    File = name,
                    Sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, "tests/Fixtures", name))))
                }).ToArray(),
                Notes = new[]
                {
                    "Sequential batch=1, application preprocessing + inference + output decoding; fixture loading and model loading excluded from steady-state samples.",
                    "Same app session settings: ORT_SEQUENTIAL, two intra-op threads, memory patterns disabled, all graph optimizations. CUDA uses provider defaults.",
                    "No automatic provider fallback on initialization/execution failure. Internal CPU graph partitions are reported by a separate profiled run.",
                    "Repeated still fixtures, original resolution. Face temporal smoothing is inactive because CapturedMs stays fixed.",
                    "Segmentation reuses private application Input via a cached delegate; output decoding and temporal blend mirror Segment, excluding publication.",
                    "CPU percentage is process CPU time / wall time, where one fully occupied core = 100%; memory is process-wide at end of case, not peak or GPU VRAM.",
                    "Not camera-to-output latency: excludes capture, scheduling, render, OBS and virtual camera. No profiler is enabled during timed runs."
                },
                Cases = cases
            };
            File.WriteAllText(output, JsonSerializer.Serialize(report, Json));
            return cases.Any(c => c.Error != null) ? 2 : 0;
        }
        catch (Exception e)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, JsonSerializer.Serialize(new { Error = e.ToString() }, Json));
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    static RawFrame ReadFrame(string file)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(file);
        bitmap.EndInit();
        var bgra = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        byte[] bytes = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(bytes, bgra.PixelWidth * 4, 0);
        return new(1, Clock.Ms, DateTimeOffset.UtcNow, bgra.PixelWidth, bgra.PixelHeight, bytes);
    }

    static object DirectMlAdapter(int index)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        factory.EnumAdapters1((uint)index, out var adapter).CheckError();
        using (adapter)
        {
            var d = adapter.Description1;
            return new { d.Description, d.VendorId, d.DeviceId, DedicatedVideoMemory = (ulong)d.DedicatedVideoMemory };
        }
    }

    static Stats Summarize(List<double> times)
    {
        var sorted = times.Order().ToArray();
        double Percentile(double p) => sorted[Math.Clamp((int)Math.Ceiling(sorted.Length * p) - 1, 0, sorted.Length - 1)];
        return new(times.Average(), sorted.Length % 2 == 0 ? (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2 : sorted[sorted.Length / 2],
            Percentile(.95), sorted[0], sorted[^1]);
    }

    static Placement ReadPlacement(string id, string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var nodes = doc.RootElement.EnumerateArray()
            .Where(e => e.TryGetProperty("cat", out var cat) && cat.GetString() == "Node")
            .Where(e => e.TryGetProperty("args", out var a) && a.TryGetProperty("provider", out _))
            .Select(e => (Name: e.GetProperty("name").GetString()!, Provider: e.GetProperty("args").GetProperty("provider").GetString()!))
            .Distinct().ToArray();
        if (nodes.Length == 0)
            throw new InvalidDataException("ORT profile contains no node provider assignments: " + path);
        return new(id, nodes.GroupBy(n => n.Provider).ToDictionary(g => g.Key, g => g.Count()));
    }

    sealed class Pipeline : IDisposable
    {
        readonly string module;
        readonly FaceInference? face;
        readonly HandInference? hands;
        readonly PoseInference? pose;
        readonly InferenceSession? segmentation;
        readonly Settings settings = new() { Models = new(Face: true, Hands: true, Pose: true), Background = new(Mode: "transparent") };
        float[]? previous;

        public Pipeline(string module, Func<string, InferenceSession> load)
        {
            this.module = module;
            switch (module)
            {
                case "face": face = new(load); break;
                case "hands": hands = new(load); break;
                case "pose": pose = new(load); break;
                case "segmentation": segmentation = load("segmentation"); break;
                default: throw new ArgumentException(module);
            }
        }

        // Diagnostic flattening and canonical ordering are excluded from timed processing.
        public Snapshot? Run(RawFrame frame, bool snapshot = false)
        {
            switch (module)
            {
                case "face":
                    var f = face!.Process(frame, "benchmark", settings);
                    return snapshot ? new(f.Landmarks.Length, f.State, f.Landmarks.SelectMany(p => new double[] { p.X, p.Y, p.Z }).Append(f.Confidence).ToArray()) : null;
                case "hands":
                    var h = hands!.Process(frame, "benchmark", settings);
                    if (!snapshot)
                        return null;
                    // Canonical ordering lets CPU/GPU output comparisons survive detection-order changes.
                    var ordered = h.Hands.OrderBy(x => x.Landmarks[0].X).ToArray();
                    return new(h.Hands.Length, string.Join(";", ordered.Select(x => x.Side + ":" + x.Gesture)),
                        ordered.SelectMany(x => x.Landmarks.SelectMany(p => new double[] { p.X, p.Y, p.Z }).Append(x.Confidence)).ToArray());
                case "pose":
                    var p = pose!.Process(frame);
                    return snapshot ? new(p.Length, string.Join(";", p.Where(x => x.Confidence >= .5f).Select(x => x.Name)),
                        p.SelectMany(x => new double[] { x.X, x.Y, x.Confidence }).ToArray()) : null;
                default:
                    using (var results = segmentation!.Run([SegmentInput(segmentation, frame)]))
                    {
                        var tensor = results.First().AsTensor<float>();
                        var shape = tensor.Dimensions.ToArray();
                        int height, width;
                        if (shape.Length == 4 && shape[1] == 1) { height = shape[2]; width = shape[3]; }
                        else if (shape.Length == 4 && shape[3] == 1) { height = shape[1]; width = shape[2]; }
                        else if (shape.Length == 3) { height = shape[1]; width = shape[2]; }
                        else throw new InvalidDataException("Unexpected segmentation output");
                        var values = tensor.ToArray();
                        if (values.Length != width * height)
                            throw new InvalidDataException("Mask shape mismatch");
                        if (previous?.Length == values.Length)
                            for (int i = 0; i < values.Length; i++)
                                values[i] = float.Lerp(values[i], previous[i], settings.Background.Smoothing);
                        previous = values;
                        return snapshot ? new(values.Length, $"mask:{width}x{height}", values.Select(v => (double)v).ToArray()) : null;
                    }
            }
        }

        public void Dispose()
        {
            face?.Dispose();
            hands?.Dispose();
            pose?.Dispose();
            segmentation?.Dispose();
        }
    }

    sealed record Model(string Id, string File, string Sha256);
    sealed record Snapshot(int Count, string Semantics, double[] Values);
    sealed record Stats(double MeanMs, double MedianMs, double P95Ms, double MinMs, double MaxMs);
    sealed record Placement(string Model, Dictionary<string, int> UniqueNodesByProvider);
    sealed record CaseResult(string Id, string Module, string Fixture, int Width, int Height,
        double LoadMs, double FirstRunMs, double[] SamplesMs, Stats? Timing,
        double? ManagedBytesPerFrame, double? ProcessCpuMsPerFrame, double? ProcessCpuPercent,
        long PrivateBytes, long WorkingSetBytes, Snapshot? Output, Placement[] Placement, string[] Profiles, string? Error);
}
