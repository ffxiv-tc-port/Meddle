using Meddle.Utils.Export;
using Meddle.Utils.Files;
using Microsoft.Extensions.Logging;
using OtterTex;
using SkiaSharp;

namespace Meddle.Utils.Helpers;

public static class ImageUtils
{
    // public static int GetStride(this TexFile.TextureFormat format, int width)
    // {
    //     return format switch
    //     {
    //         TexFile.TextureFormat.BC1_UNORM => (width + 3) / 4 * 8,
    //         TexFile.TextureFormat.BC2_UNORM => (width + 3) / 4 * 16,
    //         TexFile.TextureFormat.BC3_UNORM => (width + 3) / 4 * 16,
    //         TexFile.TextureFormat.BC5_UNORM => width * 2,
    //         TexFile.TextureFormat.BC7_UNORM => (width + 3) / 4 * 16,
    //         _ => width * 4,
    //     };
    // }

    public static TextureResource ToResource(this TexFile file)
    {
        var h = file.Header;
        D3DResourceMiscFlags flags = 0;
        if (h.Type.HasFlag(TexFile.Attribute.TextureTypeCube))
            flags |= D3DResourceMiscFlags.TextureCube;
        return new TextureResource(
            TexFile.GetDxgiFormatFromTextureFormat(h.Format),
            h.Width,
            h.Height,
            h.CalculatedMips,
            h.CalculatedArraySize,
            TexFile.GetTexDimensionFromAttribute(h.Type),
            flags,
            file.TextureBuffer);
    }

    /// <summary>
    ///     解碼後的 RGBA 像素（受管理的複本）。
    ///     ScratchImage／SKBitmap／SKData 的 span 不會讓擁有者存活，所以這裡不往外傳指標或 span。
    /// </summary>
    public readonly record struct RgbaImage(byte[] Data, int Width, int Height);

    public static unsafe byte[] ImageAsPng(this RgbaImage image)
    {
        fixed (byte* data = image.Data)
        {
            using var bitmap = new SKBitmap();
            var info = new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

            bitmap.InstallPixels(info, (IntPtr)data, image.Width * 4);

            using var str = new SKDynamicMemoryWStream();
            bitmap.Encode(str, SKEncodedImageFormat.Png, 100);

            using var encoded = str.DetachAsData();
            return encoded.ToArray();
        }
    }

    // public static TexMeta GetTexMeta(TextureResource resource)
    // {
    //     var meta = new TexMeta
    //     {
    //         Width = resource.Width,
    //         Height = resource.Height,
    //         Depth = 1, // 3D textures would have other values, but we're only handling kernelTexture->D3D11Texture2D
    //         MipLevels = resource.MipLevels,
    //         ArraySize = resource.ArraySize,
    //         Format = resource.Format,
    //         Dimension = resource.Dimension,
    //         MiscFlags = resource.MiscFlags.HasFlag(D3DResourceMiscFlags.TextureCube) ? D3DResourceMiscFlags.TextureCube : 0,
    //         MiscFlags2 = 0,
    //     };
    //     
    //     return meta;
    // }

    public static TexMeta GetTexMeta(TexFile tex)
    {
        D3DResourceMiscFlags miscFlags = 0;
        if (tex.Header.Type == TexFile.Attribute.TextureTypeCube)
        {
            miscFlags = D3DResourceMiscFlags.TextureCube;
        }

        var meta = new TexMeta
        {
            Width = tex.Header.Width,
            Height = tex.Header.Height,
            Depth = tex.Header.Depth,
            MipLevels = tex.Header.CalculatedMips,
            ArraySize = tex.Header.CalculatedArraySize,
            Format = TexFile.GetDxgiFormatFromTextureFormat(tex.Header.Format),
            Dimension = TexFile.GetTexDimensionFromAttribute(tex.Header.Type),
            MiscFlags = miscFlags,
            MiscFlags2 = 0,
        };

        return meta;
    }

    public static RgbaImage GetTexData(TexFile tex, int arrayLevel, int mipLevel, int slice)
    {
        var meta = GetTexMeta(tex);
        ReadOnlySpan<byte> source = tex.TextureBuffer;
        var (mip, item) = (mipLevel, 0);
        if (tex.Header.Type == TexFile.Attribute.TextureType2DArray)
        {
            // workaround due to ffxiv texture array weirdness
            source = tex.SliceSpan(mipLevel, arrayLevel, out _, out var sliceWidth, out var sliceHeight);
            meta.Width = sliceWidth;
            meta.Height = sliceHeight;
            meta.ArraySize = 1;
            meta.MipLevels = 1;
            (mip, slice) = (0, 0);
        }
        else if (tex.Header.Type == TexFile.Attribute.TextureTypeCube)
        {
            meta.ArraySize = 6;
            meta.MiscFlags = D3DResourceMiscFlags.TextureCube;
            (mip, item, slice) = (0, arrayLevel, 0);
        }

        using var si = ScratchImage.Initialize(meta);
        unsafe
        {
            fixed (byte* data = si.Pixels)
            {
                source.CopyTo(new Span<byte>(data, si.Pixels.Length));
            }
        }

        si.GetRGBA(out var decoded);
        using var rgba = decoded;
        var img = rgba.GetImage(mip, item, slice);
        if (img.Format != DXGIFormat.R8G8B8A8UNorm)
            throw new ArgumentException("Image must be in RGBA format.", nameof(tex));

        return new RgbaImage(img.Span.ToArray(), img.Width, img.Height);
    }

    public static byte[] GetRawRgbaData(TexFile tex, int arrayLevel, int mipLevel, int slice)
        => GetTexData(tex, arrayLevel, mipLevel, slice).Data;

    // public static unsafe SkTexture ToTexture(this Image img, Vector2? resize = null)
    // {
    //     if (img.Format != DXGIFormat.R8G8B8A8UNorm)
    //         throw new ArgumentException("Image must be in RGBA format.", nameof(img));
    //     // assume RGBA
    //     var data = img.Span;
    //     var bitmap = new SKBitmap(img.Width, img.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
    //     fixed (byte* ptr = data)
    //     {
    //         bitmap.InstallPixels(new SKImageInfo(img.Width, img.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul), (IntPtr)ptr, img.Width * 4);
    //     }
    //     
    //     if (resize != null)
    //     {
    //         bitmap = bitmap.Resize(new SKImageInfo((int)resize.Value.X, (int)resize.Value.Y, SKColorType.Rgba8888, SKAlphaType.Unpremul),
    //                                new SKSamplingOptions(SKCubicResampler.Mitchell));
    //     }
    //     
    //     return new SkTexture(bitmap);
    // }
    //
    // public static SkTexture ToTexture(this TextureResource resource, Vector2 size)
    // {
    //     if (resource.Width == (int)size.X && resource.Height == (int)size.Y)
    //     {
    //         return resource.ToTexture();
    //     }
    //     
    //     var bitmap = resource.ToBitmap();
    //     bitmap = bitmap.Resize(new SKImageInfo((int)size.X, (int)size.Y, SKColorType.Rgba8888, SKAlphaType.Unpremul), 
    //                            new SKSamplingOptions(SKCubicResampler.Mitchell));
    //     return new SkTexture(bitmap);
    // }

    public static SkTexture ToTexture(this TextureResource resource, (int width, int height)? resize = null)
    {
        using var bitmap = resource.ToBitmap();

        if (resize != null)
        {
            using var resized = bitmap.Resize(new SKImageInfo(resize.Value.width, resize.Value.height, SKColorType.Rgba8888, SKAlphaType.Unpremul),
                                              new SKSamplingOptions(SKCubicResampler.Mitchell));
            return new SkTexture(resized);
        }

        return new SkTexture(bitmap);
    }

    /// <summary>回傳的點陣圖由呼叫端 Dispose；取 GetPixelSpan 期間必須還握著它。</summary>
    public static unsafe SKBitmap ToBitmap(this TextureResource resource)
    {
        var meta = FromResource(resource);
        using var image = ScratchImage.Initialize(meta);
        // copy data - ensure destination not too short
        fixed (byte* data = image.Pixels)
        {
            var span = new Span<byte>(data, image.Pixels.Length);
            if (resource.Data.Length > span.Length)
            {
                resource.Data[..span.Length].CopyTo(span);
                Global.Logger.LogDebug("Data too large for scratch image. " +
                                       "{Length} > {Length2} " +
                                       "{Width}x{Height} {Format}\n" +
                                       "Trimmed to fit.",
                                       resource.Data.Length, span.Length, resource.Width,
                                       resource.Height, resource.Format);
            }
            else
            {
                resource.Data.CopyTo(span);
            }
        }

        image.GetRGBA(out var decoded);
        using var rgba = decoded;
        var img = rgba.GetImage(0, 0, 0);
        if (img.Format != DXGIFormat.R8G8B8A8UNorm)
            throw new ArgumentException("Image must be in RGBA format.", nameof(resource));
        
        var bitmap = new SKBitmap(img.Width, img.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pixels = bitmap.GetPixels();
        var destinationSpan = new Span<byte>((void*)pixels, img.Width * img.Height * 4);
        img.Span.CopyTo(destinationSpan);
        
        return bitmap;
    }

    public static TexMeta FromResource(TextureResource resource)
    {
        var meta = new TexMeta
        {
            Height = (int)resource.Height,
            Width = (int)resource.Width,
            Depth = 1, // 3D textures would have other values, but we're only handling kernelTexture->D3D11Texture2D
            MipLevels = (int)resource.MipLevels,
            ArraySize = (int)resource.ArraySize,
            Format = resource.Format,
            Dimension = resource.Dimension,
            MiscFlags = resource.MiscFlags.HasFlag(D3DResourceMiscFlags.TextureCube) ? D3DResourceMiscFlags.TextureCube : 0,
            MiscFlags2 = 0,
        };
        
        return meta;
    }
    
    public static byte[] AdjustStride(int oldStride, int newStride, int height, byte[] data)
    {
        if (data.Length != oldStride * height)
            throw new ArgumentException("Data length must match stride * height.", nameof(data));

        if (oldStride == newStride)
            return data;
        if (oldStride < newStride)
            throw new ArgumentException("New stride must be smaller than old stride.", nameof(newStride));

        var newData = new byte[newStride * height];
        for (var y = 0; y < height; ++y)
            Buffer.BlockCopy(data, y * oldStride, newData, y * newStride, newStride);
        return newData;
    }
}
