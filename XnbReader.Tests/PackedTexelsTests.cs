using System.Buffers.Binary;
using XnbReader.Buffers;
using XnbReader.MonoGameShims;
using Xunit;

namespace XnbReader.Tests;

public class PackedTexelsTests
{
    // Expected values were produced by SixLabors.ImageSharp 3.1.12 (the previous converter). The in-house converters
    // were checked against it exhaustively for 8/16-bit formats and all 2^32 float values, and on 20M+ texels for the
    // rest; these pin a representative texel per format, including how each one maps its channels.
    public static TheoryData<SurfaceFormat, byte[], byte[]> Goldens => new()
    {
        { SurfaceFormat.Bgr565, [0x10, 0x84], [132, 130, 132, 255] },
        { SurfaceFormat.Bgra5551, [0x1F, 0x7C], [255, 0, 255, 0] },
        { SurfaceFormat.Bgra4444, [0x84, 0xF2], [34, 136, 68, 255] },
        { SurfaceFormat.NormalizedByte2, [0x7F, 0x80], [255, 0, 0, 255] },
        { SurfaceFormat.NormalizedByte4, [0x7F, 0x00, 0x81, 0x40], [255, 128, 0, 192] },
        { SurfaceFormat.Rgba1010102, [0xFF, 0x03, 0x08, 0x80], [255, 128, 0, 170] },
        { SurfaceFormat.Rg32, [0xFF, 0xFF, 0x00, 0x80], [255, 128, 0, 255] },
        { SurfaceFormat.Rgba64, [0xFF, 0xFF, 0x00, 0x80, 0x00, 0x00, 0x80, 0x00], [255, 128, 0, 0] },
        { SurfaceFormat.Alpha8, [0x80], [0, 0, 0, 128] },
        { SurfaceFormat.Single, BitConverter.GetBytes(0.25f), [64, 64, 64, 255] },
        { SurfaceFormat.Vector2, [.. BitConverter.GetBytes(0.25f), .. BitConverter.GetBytes(0.75f)], [64, 191, 255, 255] },
        { SurfaceFormat.Vector4, [0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x3F, 0x00, 0x00, 0x80, 0xBF, 0x00, 0x00, 0x00, 0x40], [255, 128, 0, 255] },
        { SurfaceFormat.HdrBlendable, [0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x3F, 0x00, 0x00, 0x80, 0xBF, 0x00, 0x00, 0x00, 0x40], [255, 128, 0, 255] },
        // half-float formats are mapped from a signed [-1, 1] range, so 0.5 becomes 191
        { SurfaceFormat.HalfSingle, [0x00, 0x38], [191, 0, 0, 255] },
        { SurfaceFormat.HalfVector2, [0x00, 0x3C, 0x00, 0xBC], [255, 0, 0, 255] },
        { SurfaceFormat.HalfVector4, [0x00, 0x3C, 0x00, 0x00, 0x00, 0xBC, 0x00, 0x38], [255, 128, 0, 191] },
    };

    [Theory]
    [MemberData(nameof(Goldens))]
    public void ExpandToRgba32_MatchesReference(SurfaceFormat format, byte[] texel, byte[] expectedRgba)
    {
        using var packed = MemoryOwner<byte>.Allocate(texel.Length);
        texel.CopyTo(packed.Span);

        using var rgba = Texture2D.ExpandToRgba32(format, packed);

        Assert.Equal(expectedRgba, rgba.Span.ToArray());
    }

    [Fact]
    public void ExpandToRgba32_ConvertsEveryTexelInTheBuffer()
    {
        using var packed = MemoryOwner<byte>.Allocate(6);
        byte[] texels = [0x00, 0xF8, 0xE0, 0x07, 0x1F, 0x00]; // Bgr565 red, green, blue
        texels.CopyTo(packed.Span);

        using var rgba = Texture2D.ExpandToRgba32(SurfaceFormat.Bgr565, packed);

        Assert.Equal([255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255], rgba.Span.ToArray());
    }

    [Fact]
    public void ExpandToRgba32_UnsupportedFormat_ReturnsEmpty()
    {
        using var packed = MemoryOwner<byte>.Allocate(4);

        Assert.Equal(0, Texture2D.ExpandToRgba32(SurfaceFormat.Dxt1, packed).Length);
    }

    [Fact]
    public void WriteTo_ProducesPngWithMatchingHeader()
    {
        const int width = 3, height = 2;
        var data = MemoryOwner<byte>.Allocate(width * height * 4);
        data.Span.Fill(0x7F);
        using var tex = new Texture2D(SurfaceFormat.Color, width, height, data);

        using var png = new MemoryStream();
        tex.WriteTo(png);
        byte[] bytes = png.ToArray();

        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A], bytes[..8]);
        Assert.Equal("IHDR"u8.ToArray(), bytes[12..16]);
        Assert.Equal(width, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)));
        Assert.Equal(height, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
        Assert.Equal(8, bytes[24]); // bit depth
        Assert.Equal(6, bytes[25]); // colour type 6 = RGBA
    }
}
