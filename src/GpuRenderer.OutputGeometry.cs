using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;

namespace ApexCamera;

public sealed partial class GpuRenderer
{
    ID3D11PixelShader? geometryPixel;
    ID3D11Buffer? geometryConstants;

    [StructLayout(LayoutKind.Sequential)]
    struct GeometryParams
    {
        public Vector4 SizeMode, Crop, Placement, ScaleFlip, AxisX, AxisY, Normal;
    }

    // Whole-output geometry follows media, clipping and standalone particles, before presence transitions.
    ID3D11Texture2D DrawOutputGeometry(Settings settings, ID3D11Texture2D input)
    {
        foreach (var id in new[] {
            "crop",
            "transform"
        }

        )
        {
            var effect = settings.Effects.FirstOrDefault(e => e.Id == id && e.Enabled && e.Intensity > 0);
            if (effect == null)
                continue;
            float strength = effect.Intensity / 100;
            bool crop = id == "crop";
            if (crop && effect.CropLeft + effect.CropRight + effect.CropTop + effect.CropBottom == 0)
                continue;
            bool spatial = effect.TransformRotationX != 0 || effect.TransformRotationY != 0 || effect.TransformZ != 0;
            if (!crop && !spatial && effect.TransformScaleX == 100 && effect.TransformScaleY == 100 && effect.TransformX == 0 && effect.TransformY == 0 && effect.TransformRotation == 0 && !effect.TransformFlipX && !effect.TransformFlipY)
                continue;
            if (geometryPixel == null)
            {
                geometryPixel = device.CreatePixelShader(ShaderCompiler.Compile(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Shaders/OutputGeometry.hlsl")), "PS", "ps_5_0"));
                geometryConstants = device.CreateBuffer((uint)Marshal.SizeOf<GeometryParams>(), BindFlags.ConstantBuffer);
            }

            EnsureOverlayTargets();
            bool original = ReferenceEquals(input, output);
            var projection = OutputProjection.Create(effect, width, height);
            var p = new GeometryParams
            {
                SizeMode = new(width, height, crop ? 0 : 1, effect.CropResize ? 1 : 0),
                Crop = new Vector4(effect.CropLeft, effect.CropTop, effect.CropRight, effect.CropBottom) * (strength / 100),
                Placement = new(effect.TransformX * strength / 100, effect.TransformY * strength / 100, effect.TransformRotation * strength * MathF.PI / 180, spatial ? 1 : 0),
                AxisX = new(projection.AxisX, projection.Distance),
                AxisY = new(projection.AxisY, projection.Depth),
                Normal = new(projection.Normal, 0),
                ScaleFlip = new(
                1 + (effect.TransformScaleX / 100 - 1) * strength,
                1 + (effect.TransformScaleY / 100 - 1) * strength,
                effect.TransformFlipX ? -1 : 1,
                effect.TransformFlipY ? -1 : 1
            )
            };
            context.PSSetShaderResource(0, null!);
            context.PSSetShaderResource(1, null!);
            context.PSSetShaderResource(2, null!);
            context.OMSetRenderTargets(original ? overlayTarget! : target!);
            context.PSSetShader(geometryPixel);
            context.PSSetConstantBuffer(0, geometryConstants!);
            context.UpdateSubresource(in p, geometryConstants!);
            context.PSSetShaderResource(0, original ? outputView! : overlayScratchView!);
            context.Draw(3, 0);
            context.PSSetShaderResource(0, null!);
            input = original ? overlayScratch! : output!;
        }

        return input;
    }

    void DisposeOutputGeometry()
    {
        geometryPixel?.Dispose();
        geometryConstants?.Dispose();
    }
}
