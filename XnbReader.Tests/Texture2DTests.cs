using XnbReader.MonoGameShims;
using Xunit;

namespace XnbReader.Tests;

public class Texture2DTests
{
    private static byte[] BuildColorTexturePayload(int width, int height, int levelCount, params byte[][] levels)
    {
        using var body = new MemoryStream();
        using var writer = new BinaryWriter(body);

        writer.Write((int)SurfaceFormat.Color);
        writer.Write(width);
        writer.Write(height);
        writer.Write(levelCount);

        foreach (byte[] level in levels)
        {
            writer.Write(level.Length);
            writer.Write(level);
        }

        return body.ToArray();
    }

    private static byte[] BuildSingleTexelPayload(SurfaceFormat format, byte[] texel)
    {
        using var body = new MemoryStream();
        using var writer = new BinaryWriter(body);

        writer.Write((int)format);
        writer.Write(1); // width
        writer.Write(1); // height
        writer.Write(1); // level count
        writer.Write(texel.Length);
        writer.Write(texel);

        return body.ToArray();
    }

    public static TheoryData<SurfaceFormat, byte[], byte[]> PackedFormats => new()
    {
        // Bgr565 pure red (0xF800, little-endian) goes through ImageSharp's IPixel conversion
        { SurfaceFormat.Bgr565, [0x00, 0xF8], [255, 0, 0, 255] },
        // Single / Vector2 have no ImageSharp pixel type and use the explicit converters
        { SurfaceFormat.Single, BitConverter.GetBytes(1f), [255, 255, 255, 255] },
        { SurfaceFormat.Single, BitConverter.GetBytes(0f), [0, 0, 0, 255] },
        { SurfaceFormat.Vector2, [.. BitConverter.GetBytes(1f), .. BitConverter.GetBytes(0f)], [255, 0, 255, 255] },
    };

    [Theory]
    [MemberData(nameof(PackedFormats))]
    public void Read_PackedFormat_ConvertsToRgba32(SurfaceFormat format, byte[] texel, byte[] expectedRgba)
    {
        using var reader = new BinaryReader(new MemoryStream(BuildSingleTexelPayload(format, texel)));
        using var tex = Texture2D.Read(reader);

        Assert.Equal(format, tex.Format);
        Assert.Equal(expectedRgba, tex.Data.Span.ToArray());
    }

    [Fact]
    public void Read_SingleLevel_DecodesPixelDataAndUnpremultipliesAlpha()
    {
        // one fully-opaque premultiplied pixel: R=100,G=50,B=25,A=200 -> after un-premultiply,
        // scaled by 255/200
        byte[] pixel = [100, 50, 25, 200];
        byte[] payload = BuildColorTexturePayload(1, 1, levelCount: 1, pixel);

        using var reader = new BinaryReader(new MemoryStream(payload));
        using var tex = Texture2D.Read(reader);

        Assert.Equal(SurfaceFormat.Color, tex.Format);
        Assert.Equal(1, tex.Width);
        Assert.Equal(1, tex.Height);
        Assert.Equal(200, tex.Data.Span[3]); // alpha channel untouched
        Assert.True(tex.Data.Span[0] > pixel[0]); // un-premultiplied red should have scaled up
    }

    [Fact]
    public void Read_ZeroAlphaPixel_DoesNotProduceGarbage()
    {
        // a fully transparent pixel with non-zero color data is a malformed/edge-case input;
        // it must not crash or produce NaN-derived garbage via a divide-by-zero
        byte[] pixel = [200, 150, 75, 0];
        byte[] payload = BuildColorTexturePayload(1, 1, levelCount: 1, pixel);

        using var reader = new BinaryReader(new MemoryStream(payload));
        using var tex = Texture2D.Read(reader);

        // zero-alpha pixels are left untouched rather than divided-by-zero
        Assert.Equal(200, tex.Data.Span[0]);
        Assert.Equal(150, tex.Data.Span[1]);
        Assert.Equal(75, tex.Data.Span[2]);
        Assert.Equal(0, tex.Data.Span[3]);
    }

    [Fact]
    public void Read_MultipleMipLevels_ConsumesAllLevelsAndKeepsStreamInSync()
    {
        byte[] level0 = [10, 10, 10, 255, 20, 20, 20, 255, 30, 30, 30, 255, 40, 40, 40, 255]; // 2x2
        byte[] level1 = [50, 50, 50, 255]; // 1x1

        byte[] payload = BuildColorTexturePayload(2, 2, levelCount: 2, level0, level1);

        using var stream = new MemoryStream(payload);
        using var reader = new BinaryReader(stream);
        using var tex = Texture2D.Read(reader);

        // the reader must have consumed exactly the mip-1 length+data too, leaving the
        // stream positioned right at the end with nothing left unread
        Assert.Equal(payload.Length, stream.Position);
        Assert.Equal(2, tex.Width);
        Assert.Equal(2, tex.Height);
        Assert.Equal(16, tex.Data.Length); // only level 0's data is kept
    }

    [Fact]
    public void Read_Legacy_MapsRecognizedFormatsCorrectly()
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body))
        {
            writer.Write((int)SurfaceFormatLegacy.Color);
            writer.Write(1);
            writer.Write(1);
            writer.Write(1);
            byte[] pixel = [10, 20, 30, 255];
            writer.Write(pixel.Length);
            writer.Write(pixel);
        }

        using var reader = new BinaryReader(new MemoryStream(body.ToArray()));
        using var tex = Texture2D.Read(reader, legacy: true);

        Assert.Equal(SurfaceFormat.Color, tex.Format);
    }

    [Fact]
    public void Read_Legacy_UnsupportedFormat_ThrowsWithFormatNameInMessage()
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body))
        {
            writer.Write((int)SurfaceFormatLegacy.Luminance8); // has no modern equivalent decoder
            writer.Write(1);
            writer.Write(1);
            writer.Write(1);
            writer.Write(1);
            writer.Write((byte)0);
        }

        using var reader = new BinaryReader(new MemoryStream(body.ToArray()));
        var ex = Assert.Throws<NotSupportedException>(() => Texture2D.Read(reader, legacy: true));
        Assert.Contains("Luminance8", ex.Message);
    }
}
