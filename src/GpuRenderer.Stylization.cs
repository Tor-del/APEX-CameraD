using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;

namespace ApexCamera;

public sealed partial class GpuRenderer
{
    ID3D11PixelShader? stylePixel;
    ID3D11Buffer? styleConstants;

    [StructLayout(LayoutKind.Sequential)]
    struct StyleParams
    {
        public Vector4 Size, Transform, Options, Parameters, Ink, Mask, Motion;
    }

    void DrawStylization(Settings settings, bool maskValid, float barHeight, float animationTime)
    {
        foreach (var id in new[] {
            "vhs",
            "cartoon",
            "pencil",
            "stained_glass",
            "ascii",
            "outline"
        }

        )
        {
            var effect = settings.Effects.FirstOrDefault(e => e.Id == id && e.Enabled && e.Intensity > 0);
            if (effect == null)
                continue;
            if (stylePixel == null)
            {
                stylePixel = device.CreatePixelShader(ShaderCompiler.Compile(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Shaders/Stylization.hlsl")), "PS", "ps_5_0"));
                styleConstants = device.CreateBuffer((uint)Marshal.SizeOf<StyleParams>(), BindFlags.ConstantBuffer);
            }

            EnsureOverlayTargets();
            bool lines = id == "outline", vhs = id == "vhs", pencil = id == "pencil", glass = id == "stained_glass", ascii = id == "ascii";
            float Ink(int offset)
            {
                var value = Convert.ToInt32((glass ? effect.GlassLeadColor : effect.OutlineColor).Substring(offset, 2), 16) / 255f;
                return value <= .04045f ? value / 12.92f : MathF.Pow((value + .055f) / 1.055f, 2.4f);
            }

            var parameters = new StyleParams
            {
                Size = new(width, height, 0, 0),
                Transform = new(settings.Image.Mirror ? 1 : 0, settings.Image.Rotation / 90, settings.Image.Zoom, settings.Image.CropX),
                Options = new(ascii ? 5 : glass ? 4 : pencil ? 3 : vhs ? 2 : lines ? 1 : 0, effect.Target == "person" ? 1 : effect.Target == "background" ? 2 : 0, maskValid ? 1 : 0, barHeight),
                Parameters = new(
                effect.Intensity / 100,
                ascii ? effect.AsciiCellSize : glass ? effect.GlassCellSize : pencil ? effect.PencilWidth : vhs ? effect.VhsShift : lines ? effect.OutlineWidth : effect.CartoonRadius,
                ascii ? effect.AsciiContrast / 100 : glass ? effect.GlassLeadWidth : pencil ? effect.PencilDetail / 100 : vhs ? effect.VhsSpeed : (lines ? effect.OutlineSensitivity : effect.CartoonSmoothness) / 100,
                glass ? effect.GlassSaturation / 100 : pencil ? effect.PencilContrast / 100 : vhs ? effect.VhsBandHeight : lines ? effect.OutlineSoftness / 100 : effect.ColorLevels
            ),
                Ink = new(Ink(1), Ink(3), Ink(5), 0),
                Mask = new(settings.Image.CropY, settings.Background.Softness, 0, 0),
                Motion = new(animationTime % 4096,
                    ascii ? (effect.AsciiColor ? 1 : 0) : glass ? effect.GlassColorLevels : effect.PencilTexture / 100,
                    ascii ? (effect.AsciiLightBackground ? 1 : 0) : effect.PencilColor ? 1 : 0, 0)
            };
            context.PSSetShaderResource(0, null!);
            context.PSSetShaderResource(1, null!);
            context.OMSetRenderTargets(overlayTarget!);
            context.PSSetShader(stylePixel);
            context.PSSetConstantBuffer(0, styleConstants!);
            context.UpdateSubresource(in parameters, styleConstants!);
            context.PSSetShaderResource(0, outputView!);
            context.PSSetShaderResource(1, maskView!);
            context.Draw(3, 0);
            context.PSSetShaderResource(0, null!);
            context.PSSetShaderResource(1, null!);
            context.CopyResource(output!, overlayScratch!);
        }
    }

    void DisposeStylization()
    {
        stylePixel?.Dispose();
        styleConstants?.Dispose();
    }
}
