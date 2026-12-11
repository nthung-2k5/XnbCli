using XnbReader.FileFormat;
using Xunit;

namespace XnbReader.Tests;

public class XnbStreamTests
{
    [Fact]
    public void Constructor_ValidUncompressedFile_ParsesHeader()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, "hello", "world");
        using var stream = new XnbStream(new MemoryStream(bytes));

        Assert.Equal('w', stream.File.Header.Target);
        Assert.Equal(5, stream.File.Header.FormatVersion);
        Assert.False(stream.File.Header.HiDef);
        Assert.Equal(XnbFlag.Uncompressed, stream.File.Header.Flag);
        Assert.False(stream.File.Header.IsLegacy);
        Assert.False(stream.File.Header.Compressed);
    }

    [Fact]
    public void Constructor_HiDefFlag_IsDetected()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: (byte)XnbFlag.HiDef, formatVersion: 5, "x");
        using var stream = new XnbStream(new MemoryStream(bytes));

        Assert.True(stream.File.Header.HiDef);
        Assert.Equal(XnbFlag.Uncompressed, stream.File.Header.Flag);
    }

    [Fact]
    public void Constructor_LegacyFormatVersion_IsDetected()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 4, "x");
        using var stream = new XnbStream(new MemoryStream(bytes));

        Assert.True(stream.File.Header.IsLegacy);
    }

    [Fact]
    public void Constructor_InvalidMagic_ThrowsXnbException()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, "x");
        bytes[0] = (byte)'Z'; // corrupt the magic

        var ex = Assert.Throws<XnbException>(() => new XnbStream(new MemoryStream(bytes)));
        Assert.Contains("Invalid file magic", ex.Message);
    }

    [Fact]
    public void Constructor_TruncatedFile_ThrowsXnbException()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, "x");
        byte[] truncated = bytes[..^1]; // drop the last byte so fileSize no longer matches the stream length

        var ex = Assert.Throws<XnbException>(() => new XnbStream(new MemoryStream(truncated)));
        Assert.Contains("truncated", ex.Message);
    }

    [Fact]
    public void Constructor_UnrecognizedCompressionFlagCombination_ThrowsXnbException()
    {
        // Lz4 | Lzx together is not a real, valid combination, but is reachable from a single
        // corrupt/fuzzed flag byte; this must fail loudly instead of silently reading garbage.
        byte combinedFlag = (byte)(XnbFlag.Lz4 | XnbFlag.Lzx);
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: combinedFlag, formatVersion: 5, "x");

        Assert.Throws<XnbException>(() => new XnbStream(new MemoryStream(bytes)));
    }

    [Fact]
    public void Constructor_Lz4Compressed_DecompressesAndReadsContent()
    {
        byte[] bytes = TestXnbBuilder.BuildLz4StringList("hello", "world");
        using var stream = new XnbStream(new MemoryStream(bytes));
        using var reader = new StardewValley.ContentReader(stream);

        Assert.Equal(XnbFlag.Lz4, stream.File.Header.Flag);
        Assert.Equal(["hello", "world"], Assert.IsType<List<string>>(reader.LoadObject()));
    }

    [Fact]
    public void Constructor_CorruptLz4Payload_ThrowsXnbException()
    {
        byte[] bytes = TestXnbBuilder.BuildLz4StringList("hello", "world");
        bytes.AsSpan(14).Fill(0xFF); // garbage where the compressed payload should be

        Assert.Throws<XnbException>(() => new XnbStream(new MemoryStream(bytes)));
    }

    [Fact]
    public void Constructor_InvalidFile_DisposesInputStream()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, "x");
        bytes[0] = (byte)'Z';
        var input = new MemoryStream(bytes);

        Assert.Throws<XnbException>(() => new XnbStream(input));
        Assert.False(input.CanRead); // disposed, not leaked
    }

    [Fact]
    public void Length_ReflectsContentSizeOnly_NotFullFileSize()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, "hello");
        using var stream = new XnbStream(new MemoryStream(bytes));

        Assert.True(stream.Length > 0);
        Assert.True(stream.Length < bytes.Length);
    }

    [Fact]
    public void Position_TracksBytesActuallyRead()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, "hello");
        using var stream = new XnbStream(new MemoryStream(bytes));

        Assert.Equal(0, stream.Position);
        _ = stream.ReadByte();
        Assert.Equal(1, stream.Position);

        Span<byte> buffer = stackalloc byte[4];
        int read = stream.Read(buffer);
        Assert.Equal(1 + read, stream.Position);
    }

    [Fact]
    public void Position_CannotBeSet()
    {
        byte[] bytes = TestXnbBuilder.BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, "hello");
        using var stream = new XnbStream(new MemoryStream(bytes));

        Assert.Throws<NotSupportedException>(() => stream.Position = 0);
    }
}
