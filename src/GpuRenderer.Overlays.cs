using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ApexCamera;

public sealed partial class GpuRenderer
{
    ID3D11PixelShader? overlayPixel;
    ID3D11Buffer? overlayConstants;
    ID3D11Texture2D? overlayScratch;
    ID3D11RenderTargetView? overlayTarget;
    ID3D11ShaderResourceView? outputView, overlayScratchView;

    sealed class OverlayTexture(ID3D11Texture2D texture, ID3D11ShaderResourceView view, RawFrame frame) : IDisposable
    {
        public ID3D11Texture2D Texture = texture;
        public ID3D11ShaderResourceView View = view;
        public RawFrame Frame = frame;

        public void Dispose()
        {
            View.Dispose();
            Texture.Dispose();
        }
    }

    readonly Dictionary<string, OverlayTexture> overlayTextures = [];

    [StructLayout(LayoutKind.Sequential)]
    struct OverlayParams
    {
        public Vector4 CenterSize, Axes, Options;
    }

    void InvalidateOverlayTargets()
    {
        outputView?.Dispose();
        outputView = null;
        overlayScratchView?.Dispose();
        overlayScratchView = null;
        overlayTarget?.Dispose();
        overlayTarget = null;
        overlayScratch?.Dispose();
        overlayScratch = null;
    }

    void EnsureOverlayTargets()
    {
        if (overlayScratch == null)
        {
            outputView = device.CreateShaderResourceView(output!);
            overlayScratch = Texture(width, height, Format.B8G8R8A8_UNorm_SRgb, BindFlags.RenderTarget | BindFlags.ShaderResource);
            overlayScratchView = device.CreateShaderResourceView(overlayScratch);
            overlayTarget = device.CreateRenderTargetView(overlayScratch);
        }
    }

    ID3D11Texture2D DrawOverlays(IReadOnlyList<OverlayLayer>? layers, float barHeight = 0)
    {
        var ids = layers?.Select(l => l.Id).ToHashSet() ?? [];
        foreach (var id in overlayTextures.Keys.Where(id => !ids.Contains(id)).ToArray())
        {
            overlayTextures[id].Dispose();
            overlayTextures.Remove(id);
        }

        if (layers == null || layers.Count == 0)
            return output!;
        if (overlayPixel == null)
        {
            overlayPixel = device.CreatePixelShader(ShaderCompiler.Compile(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Shaders/Overlay.hlsl")), "PS", "ps_5_0"));
            overlayConstants = device.CreateBuffer((uint)Marshal.SizeOf<OverlayParams>(), BindFlags.ConstantBuffer);
        }

        EnsureOverlayTargets();
        bool onOutput = true;
        context.PSSetShader(overlayPixel);
        context.PSSetConstantBuffer(0, overlayConstants!);
        foreach (var layer in layers)
        {
            if (!overlayTextures.TryGetValue(layer.Id, out var texture) || texture.Frame.Width != layer.Media.Width || texture.Frame.Height != layer.Media.Height)
            {
                texture?.Dispose();
                var image = Texture(layer.Media.Width, layer.Media.Height, Format.B8G8R8A8_UNorm_SRgb, BindFlags.ShaderResource);
                texture = new(image, device.CreateShaderResourceView(image), layer.Media);
                overlayTextures[layer.Id] = texture;
                context.UpdateSubresource(layer.Media.Bgra, image, 0, (uint)(layer.Media.Width * 4));
            }
            else if (!ReferenceEquals(texture.Frame, layer.Media))
            {
                context.UpdateSubresource(layer.Media.Bgra, texture.Texture, 0, (uint)(layer.Media.Width * 4));
                texture.Frame = layer.Media;
            }

            context.PSSetShaderResource(0, null!);
            context.PSSetShaderResource(1, null!);
            context.OMSetRenderTargets(onOutput ? overlayTarget! : target!);
            context.PSSetShaderResource(0, onOutput ? outputView! : overlayScratchView!);
            context.PSSetShaderResource(1, texture.View);
            var parameters = new OverlayParams
            {
                CenterSize = new(layer.Center.X, layer.Center.Y, width, height),
                Axes = new(layer.AxisX.X, layer.AxisX.Y, layer.AxisY.X, layer.AxisY.Y),
                Options = new(1, barHeight, 0, 0)
            };
            context.UpdateSubresource(in parameters, overlayConstants!);
            context.Draw(3, 0);
            onOutput = !onOutput;
        }

        context.PSSetShaderResource(0, null!);
        context.PSSetShaderResource(1, null!);
        return onOutput ? output! : overlayScratch!;
    }

    void DisposeOverlays()
    {
        InvalidateOverlayTargets();
        foreach (var texture in overlayTextures.Values)
            texture.Dispose();
        overlayTextures.Clear();
        overlayPixel?.Dispose();
        overlayConstants?.Dispose();
    }
}
