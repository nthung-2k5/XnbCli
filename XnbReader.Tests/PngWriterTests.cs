using System.Buffers.Binary;
using System.IO.Compression;
using XnbReader.MonoGameShims.Helpers;
using Xunit;

namespace XnbReader.Tests;

public class PngWriterTests
{
    /// <summary>
    /// Independent reference decoder for the subset PngWriter emits (8-bit RGBA, non-interlaced): checks the
    /// signature and every chunk CRC, inflates the IDAT stream and reverses the per-row filters.
    /// </summary>
    private static (int Width, int Height, byte[] Rgba, HashSet<byte> Filters, int IdatChunks) Decode(byte[] png)
    {
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);

        int width = 0, height = 0, idatChunks = 0;
        bool sawEnd = false;
        using var compressed = new MemoryStream();

        for (int pos = 8; pos < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            var type = png.AsSpan(pos + 4, 4);
            var data = png.AsSpan(pos + 8, length);
            uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos + 8 + length));

            Assert.Equal(BitwiseCrc32([.. type, .. data]), crc);

            switch (System.Text.Encoding.ASCII.GetString(type))
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(data);
                    height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                    Assert.Equal([8, 6, 0, 0, 0], data[8..].ToArray());
                    break;
                case "IDAT":
                    compressed.Write(data);
                    idatChunks++;
                    break;
                case "IEND":
                    sawEnd = true;
                    break;
            }

            pos += 12 + length;
        }

        Assert.True(sawEnd);

        compressed.Position = 0;
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        byte[] raw = inflated.ToArray();
        int stride = width * 4;
        Assert.Equal((stride + 1) * height, raw.Length);

        byte[] rgba = new byte[stride * height];
        var filters = new HashSet<byte>();

        for (int y = 0; y < height; y++)
        {
            byte filter = raw[y * (stride + 1)];
            filters.Add(filter);

            for (int i = 0; i < stride; i++)
            {
                int a = i >= 4 ? rgba[y * stride + i - 4] : 0;
                int b = y > 0 ? rgba[(y - 1) * stride + i] : 0;
                int c = i >= 4 && y > 0 ? rgba[(y - 1) * stride + i - 4] : 0;
                int x = raw[y * (stride + 1) + 1 + i];

                int predicted = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new InvalidDataException($"bad filter {filter}")
                };

                rgba[y * stride + i] = (byte)(x + predicted);
            }
        }

        return (width, height, rgba, filters, idatChunks);

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }

    // bit-at-a-time CRC-32, deliberately not table-driven like the writer's
    private static uint BitwiseCrc32(byte[] bytes)
    {
        uint crc = 0xFFFFFFFFu;

        foreach (byte value in bytes)
        {
            crc ^= value;

            for (int k = 0; k < 8; k++)
            {
                crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
            }
        }

        return ~crc;
    }

    private static byte[] Encode(byte[] rgba, int width, int height)
    {
        using var png = new MemoryStream();
        PngWriter.Write(png, rgba, width, height);
        return png.ToArray();
    }

    public static TheoryData<string, int, int> Images => new()
    {
        { "noise", 300, 300 },       // incompressible: spans several 256 KiB IDAT chunks
        { "gradients", 97, 61 },     // odd sizes, smooth content
        { "flat", 16, 16 },
        { "single pixel", 1, 1 },
        { "single row", 513, 1 },
        { "single column", 1, 513 },
    };

    private static byte[] Generate(string kind, int width, int height)
    {
        byte[] rgba = new byte[width * height * 4];

        switch (kind)
        {
            case "noise":
                new Random(42).NextBytes(rgba);
                break;
            case "flat":
                rgba.AsSpan().Fill(0x5A);
                break;
            default:
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    rgba[i] = (byte)(x * 3);
                    rgba[i + 1] = (byte)(y * 5);
                    rgba[i + 2] = (byte)((x * y) ^ (x + y));
                    rgba[i + 3] = (byte)(255 - x - y);
                }

                break;
        }

        return rgba;
    }

    [Theory]
    [MemberData(nameof(Images))]
    public void Write_RoundTripsThroughReferenceDecoder(string kind, int width, int height)
    {
        byte[] rgba = Generate(kind, width, height);

        var decoded = Decode(Encode(rgba, width, height));

        Assert.Equal((width, height), (decoded.Width, decoded.Height));
        Assert.Equal(rgba, decoded.Rgba);
    }

    [Fact]
    public void Write_LargeIncompressibleImage_SplitsIntoSeveralIdatChunks()
    {
        Assert.True(Decode(Encode(Generate("noise", 300, 300), 300, 300)).IdatChunks > 1);
    }

    [Fact]
    public void Write_RowsSuitedToEachFilter_UsesAndInvertsAllFiveFilters()
    {
        // bands of rows, each shaped so a different filter gives the smallest residuals:
        //   flat after a noise row -> Sub (row is constant), noise -> None, repeat of the row above -> Up,
        //   horizontal ramp under the same ramp shifted -> Average / Paeth (2D gradient)
        const int width = 64, height = 40;
        byte[] rgba = new byte[width * height * 4];
        var rng = new Random(7);
        int stride = width * 4;

        for (int y = 0; y < height; y++)
        {
            var row = rgba.AsSpan(y * stride, stride);

            switch (y / 8)
            {
                case 0: rng.NextBytes(row); break;                                            // None
                case 1: rgba.AsSpan((y - 1) * stride, stride).CopyTo(row); break;             // Up
                case 2: row.Fill((byte)(y * 37)); break;                                      // Sub
                case 3: for (int i = 0; i < stride; i++) row[i] = (byte)(i * 7 + y * 11); break; // Average/Paeth
                default: for (int i = 0; i < stride; i++) row[i] = (byte)((i / 4) * (y - 31) * 3 + (i % 4) * 40); break;
            }
        }

        var decoded = Decode(Encode(rgba, width, height));

        Assert.Equal(rgba, decoded.Rgba);
        Assert.Equal(new byte[] { 0, 1, 2, 3, 4 }, decoded.Filters.Order().ToArray());
    }

    [Fact]
    public void Crc32_MatchesKnownIendValue()
    {
        // every PNG ends with the same IEND chunk, whose CRC is AE 42 60 82
        Assert.Equal(0xAE426082u, PngWriter.Crc32("IEND"u8, []));
    }

    [Fact]
    public void Write_TooLittleData_Throws()
    {
        Assert.Throws<ArgumentException>(() => PngWriter.Write(new MemoryStream(), new byte[15], 2, 2));
    }
}
