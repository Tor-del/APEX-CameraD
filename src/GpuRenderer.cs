using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;

namespace ApexCamera;

public sealed partial class GpuRenderer : IDisposable
{
    readonly ID3D11Device device;
    readonly ID3D11DeviceContext context;
    readonly ID3D11VertexShader vertex;
    readonly ID3D11PixelShader pixel;
    readonly ID3D11Buffer constants;
    readonly ID3D11SamplerState sampler, wrap;
    ID3D11Texture2D? source, output, readback, mask, noise, background;
    ID3D11ShaderResourceView? sourceView, maskView, noiseView, backgroundView;
    ID3D11RenderTargetView? target;
    int width, height, sourceWidth, sourceHeight, mw, mh, noiseSize, bw, bh;
    double? animationStart;
    double until, nextGlitch;
    bool strong;
    int pendingTrigger;
    float[]? uploadedMask;
    RawFrame? uploadedVideoBackground;

    [StructLayout(LayoutKind.Sequential)]
    struct Params
    {
        public Vector4 SizeTime, Transform, Back, Color, Ca, Fx, Glitch, Seeds, Target, Misc, Tone, MonoSepia, ColorKey, Selection, Vignette, Matte, Grain, Poster, Pixel, GrainMotion;
    }

    public string Adapter
    {
        get;
    }

    public GpuRenderer(bool software = false)
    {
        D3D11CreateDevice(
            null,
            software ? DriverType.Warp : DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_0],
            out device,
            out context
        )
            .CheckError();
        using var dxgi = device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgi.GetAdapter();
        Adapter = adapter.Description.Description;
        var code = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Shaders/Video.hlsl"));
        vertex = device.CreateVertexShader(ShaderCompiler.Compile(code, "VS", "vs_5_0"));
        pixel = device.CreatePixelShader(ShaderCompiler.Compile(code, "PS", "ps_5_0"));
        constants = device.CreateBuffer((uint)Marshal.SizeOf<Params>(), BindFlags.ConstantBuffer);
        sampler = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp));
        wrap = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipPoint, TextureAddressMode.Wrap, TextureAddressMode.Wrap, TextureAddressMode.Wrap));
        SetMask(new(0, 0, 1, 1, [0]));
        SetBackground(1, 1, [0, 0, 0, 0]);
        SetNoise(64);
    }

    ID3D11Texture2D Texture(int w, int h, Format format, BindFlags bind, ResourceUsage usage = ResourceUsage.Default, CpuAccessFlags cpu = CpuAccessFlags.None) => device.CreateTexture2D(new Texture2DDescription { Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = format, SampleDescription = new(1, 0), Usage = usage, BindFlags = bind, CPUAccessFlags = cpu });

    void Resize(int w, int h)
    {
        if (w == width && h == height)
            return;
        context.ClearState();
        InvalidateAuraTargets();
        InvalidateOverlayTargets();
        sourceView?.Dispose();
        target?.Dispose();
        source?.Dispose();
        output?.Dispose();
        readback?.Dispose();
        width = w;
        height = h;
        source = Texture(w, h, Format.B8G8R8A8_UNorm_SRgb, BindFlags.ShaderResource);
        sourceView = device.CreateShaderResourceView(source);
        output = Texture(w, h, Format.B8G8R8A8_UNorm_SRgb, BindFlags.RenderTarget | BindFlags.ShaderResource);
        target = device.CreateRenderTargetView(output);
        readback = Texture(w, h, Format.B8G8R8A8_UNorm_SRgb, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read);
    }

    void SetNoise(int size)
    {
        if (size == noiseSize)
            return;
        noiseView?.Dispose();
        noise?.Dispose();
        noiseSize = size;
        noise = Texture(size, size, Format.R8G8B8A8_UNorm, BindFlags.ShaderResource);
        noiseView = device.CreateShaderResourceView(noise);
        // Same distribution as postprocessing NoiseTexture: independent byte channels.
        var data = new byte[size * size * 4];
        Random.Shared.NextBytes(data);
        context.UpdateSubresource(data, noise, 0, (uint)(size * 4));
    }

    void SetMask(MaskFrame m)
    {
        // Compare exact bits as callers may update a mask array in place.
        if (mw == m.Width && mh == m.Height && uploadedMask != null &&
            MemoryMarshal.AsBytes(m.Values.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(uploadedMask.AsSpan())))
            return;
        if (mw != m.Width || mh != m.Height)
        {
            maskView?.Dispose();
            mask?.Dispose();
            mw = m.Width;
            mh = m.Height;
            mask = Texture(mw, mh, Format.R32_Float, BindFlags.ShaderResource);
            maskView = device.CreateShaderResourceView(mask);
        }

        context.UpdateSubresource(m.Values, mask!, 0, (uint)(mw * 4));
        if (uploadedMask?.Length != m.Values.Length)
            uploadedMask = new float[m.Values.Length];
        m.Values.CopyTo(uploadedMask!, 0);
    }

    public void SetBackground(int w, int h, byte[] data)
    {
        // This public setter still uploads mutable arrays on every call.
        uploadedVideoBackground = null;
        if (w != bw || h != bh)
        {
            backgroundView?.Dispose();
            background?.Dispose();
            bw = w;
            bh = h;
            background = Texture(w, h, Format.B8G8R8A8_UNorm_SRgb, BindFlags.ShaderResource);
            backgroundView = device.CreateShaderResourceView(background);
        }

        context.UpdateSubresource(data, background!, 0, (uint)(w * 4));
    }

    internal void SetVideoBackground(RawFrame frame)
    {
        // Decoder frames own immutable pixels; only this path can skip by identity.
        if (ReferenceEquals(frame, uploadedVideoBackground))
            return;
        SetBackground(frame.Width, frame.Height, frame.Bgra);
        uploadedVideoBackground = frame;
    }

    public void Trigger() => Interlocked.Exchange(ref pendingTrigger, 1);

    public unsafe OutputFrame Render(RawFrame f, MaskFrame? m, Settings settings, IReadOnlyList<OverlayLayer>? overlays = null, FrameTransition? transition = null)
    {
        if (!settings.Image.Enabled)
            settings = settings with
            {
                Image = new()
            };
        var w = settings.Image.Rotation is 90 or 270 ? f.Height : f.Width;
        var h = settings.Image.Rotation is 90 or 270 ? f.Width : f.Height;
        // Source dimensions can differ from output after quarter rotation.
        if (width != w || height != h || sourceWidth != f.Width || sourceHeight != f.Height)
        {
            Resize(w, h);
            sourceView?.Dispose();
            source?.Dispose();
            source = Texture(f.Width, f.Height, Format.B8G8R8A8_UNorm_SRgb, BindFlags.ShaderResource);
            sourceView = device.CreateShaderResourceView(source);
            sourceWidth = f.Width;
            sourceHeight = f.Height;
        }

        context.UpdateSubresource(f.Bgra, source!, 0, (uint)(f.Width * 4));
        animationStart ??= f.CapturedMs;
        float animationTime = (float)Math.Max(0, (f.CapturedMs - animationStart.Value) / 1000);
        var now = Clock.Ms;
        var maskValid = settings.NeedsSegmentation && m != null && m.Number <= f.Number && f.CapturedMs - m.CapturedMs >= 0 && now - m.CapturedMs <= settings.Background.MaxMaskAge;
        if (maskValid)
            SetMask(m!);
        EffectOptions? Effect(string id) => settings.Effects.FirstOrDefault(e => e.Id == id && e.Enabled && (e.Target == "frame" || settings.NeedsSegmentation));
        var tone = Effect("color_adjust");
        var mono = Effect("monochrome");
        var sepia = Effect("sepia");
        var select = Effect("selective_color");
        var vignette = Effect("vignette");
        var matte = Effect("letterbox");
        var ca = Effect("chromatic");
        var g = Effect("glitch");
        var s = Effect("scanlines");
        var grain = Effect("film_grain");
        var poster = Effect("posterize");
        var pixelate = Effect("pixelate");
        if (g != null)
        {
            SetNoise(g.NoiseSize);
            var triggered = Interlocked.Exchange(ref pendingTrigger, 0) != 0;
            if ((g.Trigger == "random" && now >= nextGlitch) || triggered)
            {
                strong = Random.Shared.NextDouble() * 100 < g.Probability;
                until = now + Between(g.MinDuration, g.MaxDuration);
                nextGlitch = until + Between(g.MinInterval, g.MaxInterval);
            }
        }
        else
        {
            until = 0;
            Interlocked.Exchange(ref pendingTrigger, 0);
        }

        var active = g != null && now < until;
        var strength = g == null ? 0 : (strong ? g.Strong : g.Weak) / 100;
        int Scope(EffectOptions? e) => e?.Target == "person" ? 1 : e?.Target == "background" ? 2 : 0;
        int GradeBit(EffectOptions? e) => e == null ? 0 : 1 << Scope(e);
        int gradeMask = GradeBit(tone) | GradeBit(mono) | GradeBit(sepia) | GradeBit(select) | GradeBit(vignette) | GradeBit(grain) | GradeBit(poster);
        var mode = Array.IndexOf(new[] { "original", "transparent", "blur", "color", "image", "video" }, settings.Background.Mode);
        // HEX/UI values are sRGB, while layer compositing and the render target operate in linear RGB.
        float Linear(int offset)
        {
            var s = Convert.ToInt32(settings.Background.Color.Substring(offset, 2), 16) / 255f;
            return s <= .04045f ? s / 12.92f : MathF.Pow((s + .055f) / 1.055f, 2.4f);
        }

        var color = new Vector4(Linear(1), Linear(3), Linear(5), 1);
        var p = new Params
        {
            SizeTime = new(w, h, (float)(now / 1000), processedInput || f.HasSourcePadding ? 1 : 0),
            Transform = new(settings.Image.Mirror ? 1 : 0, settings.Image.Rotation / 90, settings.Image.Zoom, settings.Image.CropX),
            Back = new(mode, settings.Background.Blur, settings.Background.Softness, maskValid ? 1 : 0),
            Color = color,
            Ca = new(ca?.OffsetX ?? 0, ca?.OffsetY ?? 0, ca?.Radial == true ? 1 : 0, (ca?.Modulation ?? 15) / 100),
            Fx = new((ca?.Intensity ?? 0) / 100, (s?.Density ?? 125) / 100, (s?.Intensity ?? 0) / 100, (s?.Speed ?? 0) / 100),
            Glitch = new(active ? 1 : 0, (g?.Columns ?? 5) / 100, Random.Shared.NextSingle(), strength),
            Seeds = new(
            (Random.Shared.NextSingle() * 2 - 1) * strength,
            (Random.Shared.NextSingle() * 2 - 1) * strength,
            Random.Shared.NextSingle(),
            Random.Shared.NextSingle()
        ),
            Target = new(Scope(ca), Scope(g), Scope(s), settings.Image.CropY),
            Misc = new(g?.ColorShift ?? 0, f.Width, f.Height, (tone?.Hue ?? 0) / 360),
            Tone = new(tone?.Gamma ?? 1, (tone?.Contrast ?? 0) / 100, (tone?.Brightness ?? 0) / 100, tone == null ? -1 : Scope(tone)),
            MonoSepia = new((mono?.Intensity ?? 0) / 100, Scope(mono), (sepia?.Intensity ?? 0) / 100, Scope(sepia)),
            ColorKey = new(
            Convert.ToInt32((select?.KeyColor ?? "#FF0000").Substring(1, 2), 16) / 255f,
            Convert.ToInt32((select?.KeyColor ?? "#FF0000").Substring(3, 2), 16) / 255f,
            Convert.ToInt32((select?.KeyColor ?? "#FF0000").Substring(5, 2), 16) / 255f,
            (select?.MinSaturation ?? 25) / 100
        ),
            Selection = new((select?.Intensity ?? 0) / 100, Scope(select), (select?.ColorTolerance ?? 10) / 360, (select?.ColorSoftness ?? 5) / 360),
            Vignette = new((vignette?.Intensity ?? 0) / 100, Scope(vignette), vignette?.VignetteRadius ?? .5f, vignette?.VignetteSoftness ?? .8f),
            Matte = new((matte?.BarHeight ?? 0) / 100, gradeMask, 0, 0),
            Grain = new((grain?.Intensity ?? 0) / 100, Scope(grain), grain?.GrainSize ?? 1, MathF.Floor(animationTime * (grain?.GrainEvolution ?? 24)) % 4096),
            Poster = new((poster?.Intensity ?? 0) / 100, Scope(poster), poster?.ColorLevels ?? 6, 0),
            Pixel = new(pixelate == null ? 0 : 1, Scope(pixelate), pixelate?.PixelSize ?? 12, 0),
            GrainMotion = new(
            (grain?.GrainSpeed ?? 0) * MathF.Cos((grain?.GrainDirection ?? 0) * MathF.PI / 180),
            (grain?.GrainSpeed ?? 0) * MathF.Sin((grain?.GrainDirection ?? 0) * MathF.PI / 180),
            animationTime % 4096,
            0
        )
        };
        context.UpdateSubresource(in p, constants);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.PSSetShader(pixel);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetShaderResource(0, sourceView!);
        context.PSSetShaderResource(1, maskView!);
        context.PSSetShaderResource(2, backgroundView!);
        context.PSSetShaderResource(3, noiseView!);
        context.PSSetSampler(0, sampler);
        context.PSSetSampler(1, wrap);
        context.OMSetRenderTargets(target!);
        context.RSSetViewport(0, 0, w, h);
        context.Draw(3, 0);
        DrawStylization(settings, maskValid, (matte?.BarHeight ?? 0) / 100, animationTime);
        DrawAura(settings, maskValid, (matte?.BarHeight ?? 0) / 100);
        context.CopyResource(
            readback!,
            DrawFinalEffects(settings, DrawClipping(settings, DrawOverlays(overlays, (matte?.BarHeight ?? 0) / 100)), transition, maskValid, f.CapturedMs)
        );
        var mapped = context.Map(readback!, 0, MapMode.Read);
        var result = new byte[w * h * 4];
        try
        {
            fixed (byte* dst = result)
                for (int y = 0; y < h; y++)
                    Buffer.MemoryCopy((byte*)mapped.DataPointer + y * mapped.RowPitch, dst + y * w * 4, w * 4, w * 4);
        }
        finally
        {
            context.Unmap(readback!, 0);
        }

        return new(f.Number, f.CapturedMs, w, h, result);
    }

    static double Between(int a, int b) => a + Random.Shared.NextDouble() * (b - a);

    public void Dispose()
    {
        context.ClearState();
        DisposeAura();
        DisposeClipping();
        DisposeStylization();
        DisposeParticles();
        DisposeOutputGeometry();
        DisposeOverlays();
        sourceView?.Dispose();
        maskView?.Dispose();
        noiseView?.Dispose();
        backgroundView?.Dispose();
        target?.Dispose();
        source?.Dispose();
        output?.Dispose();
        readback?.Dispose();
        mask?.Dispose();
        noise?.Dispose();
        background?.Dispose();
        constants.Dispose();
        sampler.Dispose();
        wrap.Dispose();
        vertex.Dispose();
        pixel.Dispose();
        context.Dispose();
        device.Dispose();
    }
}
