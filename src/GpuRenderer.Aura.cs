using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ApexCamera;

public sealed partial class GpuRenderer
{
    ID3D11PixelShader? auraBlur, auraComposite;
    ID3D11Buffer? auraConstants;
    ID3D11Texture2D? auraHorizontal, auraVertical;
    ID3D11ShaderResourceView? auraHorizontalView, auraVerticalView;
    ID3D11RenderTargetView? auraHorizontalTarget, auraVerticalTarget;

    [StructLayout(LayoutKind.Sequential)]
    struct AuraParams
    {
        public Vector4 SizeRadius, Transform, Options, Color;
    }

    public static float AuraPulse(float speed, float amount, double seconds) => speed <= 0 || amount <= 0 ? 1 : 1 - amount / 200 + amount / 200 * MathF.Sin((float)(seconds * speed * 2 * Math.PI));

    void DrawAura(Settings settings, bool maskValid, float barHeight)
    {
        var effect = settings.Effects.FirstOrDefault(e => e.Id == "aura" && e.Enabled && e.Intensity > 0);
        if (effect == null || !maskValid)
            return;
        if (auraBlur == null)
        {
            var code = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Shaders/Aura.hlsl"));
            auraBlur = device.CreatePixelShader(ShaderCompiler.Compile(code, "PSBlur", "ps_5_0"));
            auraComposite = device.CreatePixelShader(ShaderCompiler.Compile(code, "PSComposite", "ps_5_0"));
            auraConstants = device.CreateBuffer((uint)Marshal.SizeOf<AuraParams>(), BindFlags.ConstantBuffer);
        }

        int w = Math.Max(1, (int)(width * Math.Min(1, 512f / Math.Max(width, height)))), h = Math.Max(1, (int)(height * Math.Min(1, 512f / Math.Max(width, height))));
        if (auraHorizontal == null)
        {
            auraHorizontal = Texture(w, h, Format.R16_Float, BindFlags.RenderTarget | BindFlags.ShaderResource);
            auraVertical = Texture(w, h, Format.R16_Float, BindFlags.RenderTarget | BindFlags.ShaderResource);
            auraHorizontalView = device.CreateShaderResourceView(auraHorizontal);
            auraVerticalView = device.CreateShaderResourceView(auraVertical);
            auraHorizontalTarget = device.CreateRenderTargetView(auraHorizontal);
            auraVerticalTarget = device.CreateRenderTargetView(auraVertical);
        }

        EnsureOverlayTargets();
        float Linear(int offset)
        {
            var v = Convert.ToInt32(effect.AuraColor.Substring(offset, 2), 16) / 255f;
            return v <= .04045f ? v / 12.92f : MathF.Pow((v + .055f) / 1.055f, 2.4f);
        }

        var p = new AuraParams
        {
            SizeRadius = new(width, height, effect.AuraRadius, 0),
            Transform = new(settings.Image.Mirror ? 1 : 0, settings.Image.Rotation / 90, settings.Image.Zoom, settings.Image.CropX),
            Options = new(
            settings.Image.CropY,
            settings.Background.Softness,
            effect.Intensity / 100,
            AuraPulse(effect.AuraPulseSpeed, effect.AuraPulseAmount, Clock.Ms / 1000)
        ),
            Color = new(Linear(1), Linear(3), Linear(5), barHeight)
        };
        // Unbind previous pass resources before selecting any of them as render targets.
        for (int i = 0; i < 3; i++)
            context.PSSetShaderResource((uint)i, null!);
        context.PSSetShader(auraBlur);
        context.PSSetConstantBuffer(0, auraConstants!);
        context.UpdateSubresource(in p, auraConstants!);
        context.PSSetShaderResource(1, maskView!);
        context.OMSetRenderTargets(auraHorizontalTarget!);
        context.RSSetViewport(0, 0, w, h);
        context.Draw(3, 0);
        p.SizeRadius.W = 1;
        context.UpdateSubresource(in p, auraConstants!);
        context.OMSetRenderTargets(auraVerticalTarget!);
        context.PSSetShaderResource(0, auraHorizontalView!);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets(overlayTarget!);
        context.RSSetViewport(0, 0, width, height);
        context.PSSetShader(auraComposite!);
        context.PSSetShaderResource(0, outputView!);
        context.PSSetShaderResource(2, auraVerticalView!);
        context.Draw(3, 0);
        for (int i = 0; i < 3; i++)
            context.PSSetShaderResource((uint)i, null!);
        context.CopyResource(output!, overlayScratch!);
    }

    void InvalidateAuraTargets()
    {
        auraHorizontalView?.Dispose();
        auraVerticalView?.Dispose();
        auraHorizontalTarget?.Dispose();
        auraVerticalTarget?.Dispose();
        auraHorizontal?.Dispose();
        auraVertical?.Dispose();
        auraHorizontal = null;
        auraVertical = null;
    }

    void DisposeAura()
    {
        InvalidateAuraTargets();
        auraBlur?.Dispose();
        auraComposite?.Dispose();
        auraConstants?.Dispose();
    }
}
