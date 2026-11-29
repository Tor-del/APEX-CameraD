using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ApexCamera;

public sealed partial class GpuRenderer
{
    ID3D11PixelShader? clippingPixel;
    ID3D11Buffer? clippingConstants;
    ID3D11Texture2D? clippingImage;
    ID3D11ShaderResourceView? clippingImageView;
    string clippingKey = "";
    int clipWidth = 1, clipHeight = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct ClippingParams
    {
        public Vector4 SizeShape, Placement, Options, ImageFit;
    }

    void SetClippingImage(EffectOptions effect)
    {
        var file = new FileInfo(effect.MaskImage);
        if (!file.Exists || file.Length > 16777216)
            throw new IOException("Mask image is missing or exceeds 16 MB");
        var key = $"{file.FullName}|{file.LastWriteTimeUtc.Ticks}|{file.Length}|{effect.MaskChannel}";
        if (key == clippingKey)
            return;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(file.FullName);
        image.EndInit();
        if ((long)image.PixelWidth * image.PixelHeight > 16777216)
            throw new IOException("Mask image exceeds 16 megapixels");
        var converted = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var bgra = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(bgra, converted.PixelWidth * 4, 0);
        bool alpha = effect.MaskChannel == "alpha" || effect.MaskChannel == "auto" && Enumerable.Range(0, bgra.Length / 4).Any(i => bgra[i * 4 + 3] != 255);
        var values = new byte[bgra.Length / 4];
        for (int i = 0; i < values.Length; i++)
            values[i] = alpha ? bgra[i * 4 + 3] : (byte)(((54 * bgra[i * 4 + 2] + 183 * bgra[i * 4 + 1] + 19 * bgra[i * 4]) / 256) * bgra[i * 4 + 3] / 255);
        clippingImageView?.Dispose();
        clippingImage?.Dispose();
        clipWidth = image.PixelWidth;
        clipHeight = image.PixelHeight;
        clippingImage = Texture(clipWidth, clipHeight, Format.R8_UNorm, BindFlags.ShaderResource);
        clippingImageView = device.CreateShaderResourceView(clippingImage);
        context.UpdateSubresource(values, clippingImage, 0, (uint)clipWidth);
        clippingKey = key;
    }

    ID3D11Texture2D DrawClipping(Settings settings, ID3D11Texture2D input)
    {
        var effect = settings.Effects.FirstOrDefault(e => e.Id == "mask" && e.Enabled && e.Intensity > 0);
        if (effect == null || effect.MaskShape == "image" && effect.MaskImage == "")
            return input;
        if (clippingPixel == null)
        {
            clippingPixel = device.CreatePixelShader(ShaderCompiler.Compile(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shaders/Clipping.hlsl")), "PS", "ps_5_0"));
            clippingConstants = device.CreateBuffer((uint)Marshal.SizeOf<ClippingParams>(), BindFlags.ConstantBuffer);
        }

        if (effect.MaskShape == "image")
            SetClippingImage(effect);
        EnsureOverlayTargets();
        float fit = Math.Min(width / (float)clipWidth, height / (float)clipHeight) * effect.MaskScale;
        var p = new ClippingParams
        {
            SizeShape = new(
            width,
            height,
            Array.IndexOf(new[] { "circle", "square", "rounded", "star", "image", "triangle", "diamond", "hexagon" }, effect.MaskShape),
            effect.Intensity / 100
        ),
            Placement = new(.5f + effect.MaskX * .5f, .5f + effect.MaskY * .5f, effect.MaskScale, effect.MaskRotation * MathF.PI / 180),
            Options = new(effect.MaskFeather, effect.MaskInvert ? 1 : 0, effect.MaskCornerRadius, 0),
            ImageFit = new(clipWidth * fit, clipHeight * fit, 0, 0)
        };
        bool original = ReferenceEquals(input, output);
        context.PSSetShaderResource(0, null!);
        context.PSSetShaderResource(1, null!);
        context.OMSetRenderTargets(original ? overlayTarget! : target!);
        context.PSSetShader(clippingPixel);
        context.PSSetConstantBuffer(0, clippingConstants!);
        context.UpdateSubresource(in p, clippingConstants!);
        context.PSSetShaderResource(0, original ? outputView! : overlayScratchView!);
        context.PSSetShaderResource(1, clippingImageView!);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.PSSetShaderResource(1, null!);
        return original ? overlayScratch! : output!;
    }

    void DisposeClipping()
    {
        clippingPixel?.Dispose();
        clippingConstants?.Dispose();
        clippingImageView?.Dispose();
        clippingImage?.Dispose();
    }
}
