using System.Numerics;
using System.Runtime.InteropServices;
using Serilog;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using XnbReader.Buffers;
using XnbReader.MonoGameShims.Helpers;

namespace XnbReader.MonoGameShims;

/// <summary>
/// A decoded texture (first mip level, RGBA32, un-premultiplied). Owns a pooled buffer, so it is a class rather than a
/// record: value equality and <c>with</c> copies would alias the same buffer and lead to double disposal.
/// </summary>
public sealed class Texture2D(SurfaceFormat format, int width, int height, MemoryOwner<byte> data) : IDisposable, ICustomReader<Texture2D>
{
    public SurfaceFormat Format { get; } = format;
    public int Width { get; } = width;
    public int Height { get; } = height;
    public MemoryOwner<byte> Data { get; } = data;

    public void Dispose() => Data.Dispose();

    public static Texture2D Read(BinaryReader reader, bool legacy = false)
    {
        int formatValue = reader.ReadInt32();
        var surfaceFormat = legacy ? ParseLegacyFormat((SurfaceFormatLegacy)formatValue) : (SurfaceFormat)formatValue;

        int width = reader.ReadInt32();
        int height = reader.ReadInt32();
        int levelCount = reader.ReadInt32();

        if (levelCount > 1)
        {
            Log.Warning("Found mipcount of {0}, only the first will be used.", levelCount);
        }
        
        MemoryOwner<byte> dataOwner;

        //Convert the image data if required
        int length = reader.ReadInt32();
        switch (surfaceFormat)
        {
            case SurfaceFormat.Dxt1:
            case SurfaceFormat.Dxt3:
            case SurfaceFormat.Dxt5:
                dataOwner = DxtUtil.Decompress(reader, width, height, surfaceFormat);
                break;
            case SurfaceFormat.Color:
                dataOwner = MemoryOwner<byte>.Allocate(length);
                reader.BaseStream.ReadExactly(dataOwner.Span);
                break;
            default:
            {
                using var temp = MemoryOwner<byte>.Allocate(length);
                reader.BaseStream.ReadExactly(temp.Span);

                dataOwner = surfaceFormat switch
                {
                    SurfaceFormat.Bgr565 => DecompressPrimitive<Bgr565>(temp),
                    SurfaceFormat.Bgra5551 => DecompressPrimitive<Bgra5551>(temp),
                    SurfaceFormat.Bgra4444 => DecompressPrimitive<Bgra4444>(temp),
                    SurfaceFormat.NormalizedByte2 => DecompressPrimitive<NormalizedByte2>(temp),
                    SurfaceFormat.NormalizedByte4 => DecompressPrimitive<NormalizedByte4>(temp),
                    SurfaceFormat.Rgba1010102 => DecompressPrimitive<Rgba1010102>(temp),
                    SurfaceFormat.Rg32 => DecompressPrimitive<Rg32>(temp),
                    SurfaceFormat.Rgba64 => DecompressPrimitive<Rgba64>(temp),
                    SurfaceFormat.Alpha8 => DecompressPrimitive<A8>(temp),
                    SurfaceFormat.Single => Decompress<float>(temp, static v => new Rgba32(v, v, v)),
                    SurfaceFormat.Vector2 => Decompress<Vector2>(temp, static v => new Rgba32(new Vector3(v, 1))),
                    SurfaceFormat.HdrBlendable or SurfaceFormat.Vector4 => DecompressPrimitive<RgbaVector>(temp),
                    SurfaceFormat.HalfSingle => DecompressPrimitive<HalfSingle>(temp),
                    SurfaceFormat.HalfVector2 => DecompressPrimitive<HalfVector2>(temp),
                    SurfaceFormat.HalfVector4 => DecompressPrimitive<HalfVector4>(temp),
                    _ => MemoryOwner<byte>.Empty
                };

                if (dataOwner.Length == 0)
                {
                    throw new NotSupportedException($"Non-implemented Texture2D format type ({surfaceFormat}) found.");
                }
                break;
            }
        }

        // discard any remaining mip levels so the stream stays in sync for subsequent reads
        for (int level = 1; level < levelCount; level++)
        {
            int skipLength = reader.ReadInt32();
            _ = reader.ReadBytes(skipLength);
        }

        var data = dataOwner.Span;

        // add the alpha channel into the image
        for (int i = 0; i < data.Length; i += 4)
        {
            byte alpha = data[i + 3];
            if (alpha == 0)
            {
                continue;
            }

            float inverseAlpha = 255f / alpha;
            data[i] = (byte)Math.Min(MathF.Ceiling(data[i] * inverseAlpha), 255);
            data[i + 1] = (byte)Math.Min(MathF.Ceiling(data[i + 1] * inverseAlpha), 255);
            data[i + 2] = (byte)Math.Min(MathF.Ceiling(data[i + 2] * inverseAlpha), 255);
        }

        return new Texture2D(surfaceFormat, width, height, dataOwner);

        static MemoryOwner<byte> DecompressPrimitive<TPixel>(MemoryOwner<byte> data) where TPixel: unmanaged, IPixel<TPixel>
        {
            var span = MemoryMarshal.Cast<byte, TPixel>(data.Span);

            var decompressed = MemoryOwner<byte>.Allocate(span.Length * 4);
            var decompressedSpan = MemoryMarshal.Cast<byte, Rgba32>(decompressed.Span);

            for (int i = 0; i < span.Length; i++)
            {
                span[i].ToRgba32(ref decompressedSpan[i]);
            }

            return decompressed;
        }

        // ImageSharp has no pixel types for SurfaceFormat.Single / Vector2, so those two rare formats
        // pass an explicit converter instead of implementing the whole IPixel<T> surface.
        static MemoryOwner<byte> Decompress<TTexel>(MemoryOwner<byte> data, Func<TTexel, Rgba32> toRgba32) where TTexel: unmanaged
        {
            var span = MemoryMarshal.Cast<byte, TTexel>(data.Span);

            var decompressed = MemoryOwner<byte>.Allocate(span.Length * 4);
            var decompressedSpan = MemoryMarshal.Cast<byte, Rgba32>(decompressed.Span);

            for (int i = 0; i < span.Length; i++)
            {
                decompressedSpan[i] = toRgba32(span[i]);
            }

            return decompressed;
        }
    }

    private static SurfaceFormat ParseLegacyFormat(SurfaceFormatLegacy legacy) => legacy switch
    {
        SurfaceFormatLegacy.Color => SurfaceFormat.Color,
        SurfaceFormatLegacy.Bgr32 => SurfaceFormat.Bgr32,
        SurfaceFormatLegacy.Rgba1010102 => SurfaceFormat.Rgba1010102,
        SurfaceFormatLegacy.Rg32 => SurfaceFormat.Rg32,
        SurfaceFormatLegacy.Rgba64 => SurfaceFormat.Rgba64,
        SurfaceFormatLegacy.Bgr565 => SurfaceFormat.Bgr565,
        SurfaceFormatLegacy.Bgra5551 => SurfaceFormat.Bgra5551,
        SurfaceFormatLegacy.Bgra4444 => SurfaceFormat.Bgra4444,
        SurfaceFormatLegacy.Alpha8 => SurfaceFormat.Alpha8,
        SurfaceFormatLegacy.NormalizedByte2 => SurfaceFormat.NormalizedByte2,
        SurfaceFormatLegacy.NormalizedByte4 => SurfaceFormat.NormalizedByte4,
        SurfaceFormatLegacy.Single => SurfaceFormat.Single,
        SurfaceFormatLegacy.Vector2 => SurfaceFormat.Vector2,
        SurfaceFormatLegacy.Vector4 => SurfaceFormat.Vector4,
        SurfaceFormatLegacy.HalfSingle => SurfaceFormat.HalfSingle,
        SurfaceFormatLegacy.HalfVector2 => SurfaceFormat.HalfVector2,
        SurfaceFormatLegacy.HalfVector4 => SurfaceFormat.HalfVector4,
        SurfaceFormatLegacy.Dxt1 => SurfaceFormat.Dxt1,
        SurfaceFormatLegacy.Dxt3 => SurfaceFormat.Dxt3,
        SurfaceFormatLegacy.Dxt5 => SurfaceFormat.Dxt5,
        _ => throw new NotSupportedException($"Legacy Texture2D surface format '{legacy}' ({(int)legacy}) is not supported.")
    };

    public void WriteTo(Stream stream)
    {
        using var image = Image.LoadPixelData<Rgba32>(Data.Span, Width, Height);
        image.SaveAsPng(stream);
    }
}
