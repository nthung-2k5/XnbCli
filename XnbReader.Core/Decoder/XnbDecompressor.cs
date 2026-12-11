using K4os.Compression.LZ4;
using XnbReader.Buffers;
using XnbReader.FileFormat;

namespace XnbReader.Decoder;

internal static class XnbDecompressor
{
    /// <summary>
    /// Returns a readable stream over the decompressed content that follows the compressed prologue.
    /// The caller owns both <paramref name="input"/> and the returned stream.
    /// </summary>
    /// <exception cref="XnbException">The flag is not exactly one supported compression scheme.</exception>
    public static Stream Open(Stream input, XnbFlag flag, int fileSize, int decompressedSize) => flag switch
    {
        XnbFlag.Lzx => new LzxDecoderStream(input, decompressedSize, fileSize - XnbHeader.CompressedPrologueSize),
        XnbFlag.Lz4 => DecodeLz4(input, decompressedSize),
        _ => throw new XnbException($"Unrecognized or unsupported compression flag: {flag}")
    };

    private static MemoryStream DecodeLz4(Stream input, int decompressedSize)
    {
        input.Position = XnbHeader.CompressedPrologueSize;

        using var compressedBytes = MemoryOwner<byte>.Allocate((int)(input.Length - input.Position));
        input.ReadExactly(compressedBytes.Span);

        byte[] bytes = new byte[decompressedSize];
        // LZ4Codec.Decode returns a negative/short length instead of throwing on corrupt input
        if (LZ4Codec.Decode(compressedBytes.Span, bytes) != decompressedSize)
        {
            throw new XnbException("Decompression failed.");
        }

        return new MemoryStream(bytes);
    }
}
