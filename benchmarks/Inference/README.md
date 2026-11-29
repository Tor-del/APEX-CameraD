# Inference backend prototype

This Windows x64 console benchmark compares CPU, DirectML and CUDA on the application's current models. It references the compiled application's `FaceInference`, `HandInference`, `PoseInference` and segmentation input preparation. It does not add CUDA to the application UI or change its runtime package.

## Run

Requires .NET 10 SDK, the repository's six models and existing test fixtures. CUDA requires an NVIDIA GPU, a compatible driver, CUDA 12.8+ runtime libraries and cuDNN 9 for ONNX Runtime 1.24.4. A complete CUDA Toolkit installation is unnecessary. See [ORT CUDA requirements](https://onnxruntime.ai/docs/execution-providers/CUDA-ExecutionProvider.html).

From the repository root:

```powershell
./benchmarks/Inference/Run.ps1 -CudaBin 'C:/path/to/cuda/bin', 'C:/path/to/cudnn/bin'
```

`-CudaBin` only changes PATH for this run and its child processes. Existing PyTorch `torch/lib` directories containing compatible runtime DLLs can also be used. Nothing is installed system-wide. The caller supplies these paths; the runner does not search other applications' caches.

Alternatively, provision runtime dependencies into the ignored workspace artifacts directory with Python/pip:

```powershell
python -m pip install --target artifacts/cuda-deps --no-deps nvidia-cuda-runtime-cu12==12.8.90 nvidia-cublas-cu12==12.8.4.1 nvidia-cudnn-cu12==9.10.2.21
```

Pass the directories containing the installed DLLs to `-CudaBin` (the exact layout depends on the wheel). Verify versions against the pinned ORT release. The CUDA version printed by `nvidia-smi` describes driver support, not an installed runtime.

The runner builds the Release application, then builds the benchmark twice with separate intermediate/output directories. CPU and DirectML use `Microsoft.ML.OnnxRuntime.DirectML`; CUDA uses the Windows-only `Microsoft.ML.OnnxRuntime.Gpu.Windows`. Both are pinned to **1.24.4**, matching the app. The compiled application assembly is referenced directly so its DirectML native dependency is not pulled into the CUDA worker. Do not copy native DLLs between the two outputs.

Defaults: 100 timed iterations, 20 warmup iterations after the first call, three rounds. Backend order rotates CPU → DirectML → CUDA, DirectML → CUDA → CPU, CUDA → CPU → DirectML. Processes and providers never run concurrently. Close other heavy workloads for less noise. `-Device 0` is passed separately to DirectML and CUDA; indices are not guaranteed to identify the same adapter on multi-GPU machines. Check the recorded DirectML adapter and NVIDIA inventory.

`-IncludeCudaNhwc` adds a fourth candidate, `CUDA-NHWC`, with the single provider option `prefer_nhwc=1`. ORT then prefers supported NHWC kernels and inserts layout transformations as needed. This can help convolution models but can also introduce overhead. All other settings and models stay identical. See [the provider option](https://onnxruntime.ai/docs/execution-providers/CUDA-ExecutionProvider.html#prefer_nhwc).

```powershell
./benchmarks/Inference/Run.ps1 -SkipBuild -Samples 100 -Warmup 20 -Rounds 3 -CudaBin 'C:/path/to/torch/lib' -OutputDirectory artifacts/my-inference-run
./benchmarks/Inference/Summarize.ps1 -Directory artifacts/my-inference-run
```

## What is measured

- Face on `astronaut.png`: detector + mesh, 478 landmarks.
- Hands on five fixtures: palm detector + one/two landmark calls, including two hands and gesture labels.
- Body on `pose.jpg`: RTMPose preprocessing + inference + SimCC decoding.
- Segmentation on `astronaut.png`: application preprocessing + inference + mask decoding + temporal blend.

Frames retain fixture resolution. There is no image decoding, camera, renderer, output encoding, event publication, gesture-rule evaluation or rate limiting inside the timed loop. Real source frames are resized/cropped into model input tensors by the existing application code. Batch size is one. Session settings match the app: sequential execution, two intra-op threads, memory patterns disabled, all graph optimizations. CUDA provider options remain at defaults, including TF32 behavior. No reduced-precision model conversion or I/O binding is used.

First-call and session-load times are separate from steady-state samples. Model SHA-256 hashes are checked before any sessions are created. All repeated frames have the same capture timestamp, so face temporal smoothing is inactive. Segmentation mirrors the app's mask decoding and smoothing, excluding stale-result/publication checks. Its input preparation is called through a cached delegate to the private `TrackingEngine.Input`; the benchmark fails if that implementation changes incompatibly. Snapshot flattening, comparison, image loading and file serialization are outside the timed loop.

GPU sessions do not silently retry the entire pipeline on CPU. Initialization/execution failures are recorded with nonzero exit status. ORT can still place individual graph nodes on CPU. To verify that, the runner executes **separate untimed profiling processes** after measurement. Their profiles record unique node names by provider for each of the six models. Profiling is disabled in all timing processes. DirectML may represent a fused GPU subgraph as one node, so node counts are not comparable measures of GPU utilization.

Each case must return the expected landmark/detection count and finite output values. Hand observations are ordered by wrist X only for output comparison. Semantic output labels, maximum absolute difference and RMS difference versus CPU are diagnostics, not a validated accuracy score. Vectors mix coordinates/confidence (and Z for face/hands); mask values are probabilities. Inspect changes before deciding on product defaults. These still fixtures do not validate tracking stability, temporal jitter, threshold behavior or all camera conditions.

## Reports

The output directory contains:

- `summary.html`: readable timing table.
- `summary.json`: pooled median/P95, per-round medians, load/first-call times, output drift, placement, environment and errors.
- `timings.csv`: compact timing export.
- `round-*.json`: raw samples and representative output arrays.
- `placement-*.json` and `profile-*.json`: per-case node assignment summaries and ORT traces.
- `*.log`: worker output and provider warnings.

CPU time includes all process threads. CPU percentage uses one fully occupied core = 100%. Managed allocation estimates exclude native allocations. Private/working-set bytes are process-wide snapshots at case completion, not peaks, per-model allocations or VRAM. Later cases may inherit allocator/device caches from earlier cases. Background CPU/GPU load and power state remain uncontrolled.

Use results to select a backend per module, not to claim camera FPS or OBS latency. Before shipping CUDA, compare the real camera pipeline with rendering/OBS active, test multiple NVIDIA generations and validate installation/fallback behavior on clean systems. This prototype intentionally leaves the application's DirectML package and backend settings unchanged.

## Recorded result: RTX 5080, 2026-11-29

The [recorded summary](results/rtx5080-2026-11-29.json) is the separate series started after the user reported unloading the computer: Ryzen 9 5900X, RTX 5080, driver 621.24, ORT 1.24.4, CUDA 12.9 runtime from PyTorch 2.8.0, cuDNN 9.10.2.21. Four rotated rounds, 30 warmup calls and 150 measured calls per case/provider per round: **600 samples per combination**, 19,200 measured pipeline invocations in total. Background load and power states were not locked. Per-round variation is present, especially on CPU, so very small differences should not be treated as a reliable win.

Pooled median latency in milliseconds, including input preparation and result decoding:

| Case | CPU | DirectML | CUDA default | CUDA NHWC |
| --- | ---: | ---: | ---: | ---: |
| Face | 7.362 | 4.772 | 8.080 | 8.159 |
| One hand, thumb up | 10.091 | 3.050 | 6.221 | 6.360 |
| Two hands | 13.569 | 4.234 | 8.748 | 8.927 |
| RTMPose | 21.245 | 4.649 | 4.732 | 5.239 |
| Segmentation | 5.778 | 3.530 | 4.573 | 4.986 |

DirectML is the useful default on this machine and these models. CUDA default is about 1.7 times slower for face and about twice as slow for hands. RTMPose median is effectively tied; its P95 is 5.745 ms on DirectML versus 7.363 ms on CUDA. NHWC does not establish a benefit. These findings do not justify shipping CUDA as a performance feature for the current model set without further work or evidence from other hardware.

All 32 case/provider combinations completed four rounds and independent placement profiles without errors. GPU profiles show GPU-assigned nodes in all six models. Detection counts and semantic labels matched CPU across all four rounds. Results are not bit-identical: for the representative default-CUDA segmentation snapshot, maximum absolute mask difference versus CPU was 0.02515 and RMS difference was 0.000428. This is not a full quality evaluation.

The first-ever observed CUDA face call during setup took about 59 seconds, with a subsequent hand call taking about 7.5 seconds; [the observation](results/first-cuda-invocation.json) is kept separately. This is one startup observation with uncontrolled driver/cuDNN cache state, not a typical startup-time claim. Repeated-process startup timings are in the main summary. Startup tuning, CUDA Graphs and I/O binding remain untested.

Full raw samples, snapshots, logs and traces from this session are in `artifacts/inference-benchmark/rtx5080-2026-11-29-unloaded/` (ignored by Git). The compact summary above is retained with the prototype sources.
