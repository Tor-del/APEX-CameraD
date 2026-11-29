using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ApexCamera;

public sealed partial class GpuRenderer
{
    ID3D11PixelShader? particlePixel;
    ID3D11Buffer? particleConstants;
    ID3D11Texture2D? transitionImage;
    ID3D11ShaderResourceView? transitionView;
    OutputFrame? transitionSource;
    int transitionWidth, transitionHeight;
    bool processedInput;

    [StructLayout(LayoutKind.Sequential)]
    struct ParticleParams
    {
        public Vector4 Size, Options, Transform, Mask;
    }

    public OutputFrame RenderProcessed(OutputFrame frame, EffectOptions[] effects, MaskFrame? mask = null, FrameTransition? transition = null, bool isolateState = false)
    {
        var priorUntil = until;
        var priorNext = nextGlitch;
        bool priorStrong = strong;
        int priorPending = isolateState ? Interlocked.Exchange(ref pendingTrigger, 0) : 0;
        processedInput = true;
        try
        {
            return Render(
                new(frame.Number, frame.CapturedMs, DateTimeOffset.UtcNow, frame.Width, frame.Height, frame.Bgra),
                mask,
                new()
                {
                    Effects = effects
                },
                null,
                transition
            );
        }
        finally
        {
            processedInput = false;
            if (isolateState)
            {
                until = priorUntil;
                nextGlitch = priorNext;
                strong = priorStrong;
                Interlocked.CompareExchange(ref pendingTrigger, priorPending, 0);
            }
        }
    }

    public OutputFrame RenderTriggered(OutputFrame frame, EffectOptions effect, MaskFrame? mask = null) => RenderProcessed(frame, [effect with { Enabled = true, Target = effect.Id == "aura" ? "person" : "frame" }], mask, isolateState: true);

    public OutputFrame BlendFrames(OutputFrame from, OutputFrame to, float amount)
    {
        if (amount <= 0)
            return from;
        if (amount >= 1)
            return to;
        return RenderProcessed(to, [], transition: new(from, new()
        {
            Id = "blend"
        }, amount), isolateState: true);
    }

    public OutputFrame OverFrames(OutputFrame background, OutputFrame foreground) => RenderProcessed(foreground, [], transition: new(background, new() { Id = "over" }, 1), isolateState: true);

    ID3D11Texture2D DrawFinalEffects(Settings settings, ID3D11Texture2D input, FrameTransition? transition, bool maskValid, double time)
    {
        var effect = settings.Effects.FirstOrDefault(e => e.Enabled && e.Id == "disintegrate");
        if (effect != null && effect.ParticleAmount > 0 && effect.Intensity > 0)
            input = ParticlePass(input, null, effect, effect.ParticleAmount / 100, 0, settings, maskValid);
        input = DrawOutputGeometry(settings, input);
        if (transition != null)
            input = ParticlePass(input, transition.From, transition.Effect, transition.Progress, transition.Effect.Id == "over" ? 4 : 3, settings, maskValid);
        return input;
    }

    ID3D11Texture2D ParticlePass(ID3D11Texture2D input, OutputFrame? from, EffectOptions effect, float progress, int mode, Settings settings, bool maskValid)
    {
        if (particlePixel == null)
        {
            particlePixel = device.CreatePixelShader(ShaderCompiler.Compile(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Shaders/Particles.hlsl")), "PS", "ps_5_0"));
            particleConstants = device.CreateBuffer((uint)Marshal.SizeOf<ParticleParams>(), BindFlags.ConstantBuffer);
        }

        if (from != null && !ReferenceEquals(from, transitionSource))
        {
            if (transitionImage == null || transitionWidth != from.Width || transitionHeight != from.Height)
            {
                transitionView?.Dispose();
                transitionImage?.Dispose();
                transitionWidth = from.Width;
                transitionHeight = from.Height;
                transitionImage = Texture(from.Width, from.Height, Format.B8G8R8A8_UNorm_SRgb, BindFlags.ShaderResource);
                transitionView = device.CreateShaderResourceView(transitionImage);
            }

            context.UpdateSubresource(from.Bgra, transitionImage, 0, (uint)(from.Width * 4));
            transitionSource = from;
        }

        EnsureOverlayTargets();
        bool original = ReferenceEquals(input, output);
        var p = new ParticleParams
        {
            Size = new(width, height, effect.ParticleSize, effect.ParticleTravel),
            Options = new(progress, mode, effect.Intensity / 100, mode == 0 ? (effect.Target == "person" ? 1 : effect.Target == "background" ? 2 : 0) : 0),
            Transform = new(settings.Image.Mirror ? 1 : 0, settings.Image.Rotation / 90, settings.Image.Zoom, settings.Image.CropX),
            Mask = new(settings.Image.CropY, settings.Background.Softness, maskValid ? 1 : 0, 0)
        };
        context.PSSetShaderResource(0, null!);
        context.PSSetShaderResource(1, null!);
        context.PSSetShaderResource(2, null!);
        context.OMSetRenderTargets(original ? overlayTarget! : target!);
        context.PSSetShader(particlePixel);
        context.PSSetConstantBuffer(0, particleConstants!);
        context.UpdateSubresource(in p, particleConstants!);
        context.PSSetShaderResource(0, original ? outputView! : overlayScratchView!);
        context.PSSetShaderResource(1, from == null ? (original ? outputView! : overlayScratchView!) : transitionView!);
        context.PSSetShaderResource(2, maskView!);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.PSSetShaderResource(1, null!);
        context.PSSetShaderResource(2, null!);
        return original ? overlayScratch! : output!;
    }

    void DisposeParticles()
    {
        particlePixel?.Dispose();
        particleConstants?.Dispose();
        transitionView?.Dispose();
        transitionImage?.Dispose();
    }
}
