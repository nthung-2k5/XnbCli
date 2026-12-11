using System.Runtime.CompilerServices;
using Serilog;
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

                dataOwner = ExpandToRgba32(surfaceFormat, temp);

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
    }

    /// <summary>
    /// Expands packed texels of <paramref name="format"/> into RGBA32, or returns an empty buffer if the format has no
    /// converter (block-compressed and <see cref="SurfaceFormat.Color"/> data are handled by the caller).
    /// </summary>
    internal static MemoryOwner<byte> ExpandToRgba32(SurfaceFormat format, MemoryOwner<byte> packed) => format switch
    {
        SurfaceFormat.Bgr565 => Expand<Bgr565Texel>(packed),
        SurfaceFormat.Bgra5551 => Expand<Bgra5551Texel>(packed),
        SurfaceFormat.Bgra4444 => Expand<Bgra4444Texel>(packed),
        SurfaceFormat.NormalizedByte2 => Expand<NormalizedByte2Texel>(packed),
        SurfaceFormat.NormalizedByte4 => Expand<NormalizedByte4Texel>(packed),
        SurfaceFormat.Rgba1010102 => Expand<Rgba1010102Texel>(packed),
        SurfaceFormat.Rg32 => Expand<Rg32Texel>(packed),
        SurfaceFormat.Rgba64 => Expand<Rgba64Texel>(packed),
        SurfaceFormat.Alpha8 => Expand<Alpha8Texel>(packed),
        SurfaceFormat.Single => Expand<SingleTexel>(packed),
        SurfaceFormat.Vector2 => Expand<Vector2Texel>(packed),
        SurfaceFormat.HdrBlendable or SurfaceFormat.Vector4 => Expand<Vector4Texel>(packed),
        SurfaceFormat.HalfSingle => Expand<HalfSingleTexel>(packed),
        SurfaceFormat.HalfVector2 => Expand<HalfVector2Texel>(packed),
        SurfaceFormat.HalfVector4 => Expand<HalfVector4Texel>(packed),
        _ => MemoryOwner<byte>.Empty
    };

    private static MemoryOwner<byte> Expand<TTexel>(MemoryOwner<byte> packed) where TTexel : unmanaged, IPackedTexel
    {
        var rgba = MemoryOwner<byte>.Allocate(packed.Length / Unsafe.SizeOf<TTexel>() * 4);
        PackedTexels.ToRgba32<TTexel>(packed.Span, rgba.Span);
        return rgba;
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

    /// <summary>Encodes the texture as a PNG.</summary>
    public void WriteTo(Stream stream) => PngWriter.Write(stream, Data.Span, Width, Height);
}
