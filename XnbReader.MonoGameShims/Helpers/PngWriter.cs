using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;

namespace XnbReader.MonoGameShims.Helpers;

/// <summary>
/// Minimal PNG encoder for 8-bit RGBA images: adaptive per-row filtering and the runtime's own zlib
/// (<see cref="ZLibStream"/>), so no imaging package is needed.
/// </summary>
internal static class PngWriter
{
    private const int BytesPerPixel = 4;

    // PNG filter types (spec section 9.2)
    private const byte FilterNone = 0, FilterSub = 1, FilterUp = 2, FilterAverage = 3, FilterPaeth = 4;

    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] CrcTable = CreateCrcTable();

    /// <summary>Writes <paramref name="rgba"/> (rows of R, G, B, A bytes, top to bottom) as a PNG.</summary>
    public static void Write(Stream output, ReadOnlySpan<byte> rgba, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

        int stride = checked(width * BytesPerPixel);

        if (rgba.Length < (long)stride * height)
        {
            throw new ArgumentException($"Expected at least {(long)stride * height} bytes of RGBA data, got {rgba.Length}.", nameof(rgba));
        }

        output.Write(Signature);

        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;  // bit depth
        header[9] = 6;  // colour type: truecolour with alpha
        header[10] = 0; // compression: deflate
        header[11] = 0; // filter method: adaptive
        header[12] = 0; // no interlace
        WriteChunk(output, "IHDR"u8, header);

        WriteImageData(output, rgba, stride, height);

        WriteChunk(output, "IEND"u8, []);
    }

    private static void WriteImageData(Stream output, ReadOnlySpan<byte> rgba, int stride, int height)
    {
        // one scratch row (filter byte + data) per filter type, plus an all-zero "previous row" for the first line
        int rowLength = stride + 1;
        byte[] scratch = ArrayPool<byte>.Shared.Rent(rowLength * 5 + stride);

        try
        {
            var zeroRow = scratch.AsSpan(rowLength * 5, stride);
            zeroRow.Clear();

            using var idat = new IdatChunkStream(output);

            // Filtered strategy is zlib's recommendation for PNG-filtered data (mostly small values)
            using (var zlib = new ZLibStream(idat, new ZLibCompressionOptions { CompressionLevel = 6, CompressionStrategy = ZLibCompressionStrategy.Filtered }))
            {
                ReadOnlySpan<byte> previous = zeroRow;

                for (int y = 0; y < height; y++)
                {
                    var current = rgba.Slice(y * stride, stride);
                    zlib.Write(FilterRow(current, previous, scratch.AsSpan(0, rowLength * 5), rowLength));
                    previous = current;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>
    /// Applies all five filters to <paramref name="row"/> and returns the one with the smallest sum of absolute
    /// (signed) residuals: the standard libpng heuristic for picking a filter per row.
    /// </summary>
    private static ReadOnlySpan<byte> FilterRow(ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, Span<byte> scratch, int rowLength)
    {
        var none = scratch[..rowLength];
        var sub = scratch.Slice(rowLength, rowLength);
        var up = scratch.Slice(rowLength * 2, rowLength);
        var average = scratch.Slice(rowLength * 3, rowLength);
        var paeth = scratch.Slice(rowLength * 4, rowLength);

        none[0] = FilterNone;
        sub[0] = FilterSub;
        up[0] = FilterUp;
        average[0] = FilterAverage;
        paeth[0] = FilterPaeth;

        int sumNone = 0, sumSub = 0, sumUp = 0, sumAverage = 0, sumPaeth = 0;

        for (int i = 0; i < row.Length; i++)
        {
            byte x = row[i];
            byte a = i >= BytesPerPixel ? row[i - BytesPerPixel] : (byte)0;      // left
            byte b = previous[i];                                                 // above
            byte c = i >= BytesPerPixel ? previous[i - BytesPerPixel] : (byte)0; // upper left

            byte fSub = (byte)(x - a);
            byte fUp = (byte)(x - b);
            byte fAverage = (byte)(x - ((a + b) >> 1));
            byte fPaeth = (byte)(x - PaethPredictor(a, b, c));

            none[i + 1] = x;
            sub[i + 1] = fSub;
            up[i + 1] = fUp;
            average[i + 1] = fAverage;
            paeth[i + 1] = fPaeth;

            sumNone += Math.Abs((int)(sbyte)x);
            sumSub += Math.Abs((int)(sbyte)fSub);
            sumUp += Math.Abs((int)(sbyte)fUp);
            sumAverage += Math.Abs((int)(sbyte)fAverage);
            sumPaeth += Math.Abs((int)(sbyte)fPaeth);
        }

        var best = none;
        int bestSum = sumNone;

        if (sumSub < bestSum) { best = sub; bestSum = sumSub; }
        if (sumUp < bestSum) { best = up; bestSum = sumUp; }
        if (sumAverage < bestSum) { best = average; bestSum = sumAverage; }
        if (sumPaeth < bestSum) { best = paeth; }

        return best;
    }

    private static byte PaethPredictor(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);

        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> buffer = stackalloc byte[4];

        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        output.Write(buffer);
        output.Write(type);
        output.Write(data);

        BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc32(type, data));
        output.Write(buffer);
    }

    /// <summary>CRC-32 (ISO 3309, as used by PNG) over the chunk type followed by its data.</summary>
    internal static uint Crc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data) => ~Update(Update(0xFFFFFFFFu, type), data);

    private static uint Update(uint crc, ReadOnlySpan<byte> bytes)
    {
        var table = CrcTable;

        foreach (byte value in bytes)
        {
            crc = table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] CreateCrcTable()
    {
        uint[] table = new uint[256];

        for (uint n = 0; n < 256; n++)
        {
            uint c = n;

            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    /// <summary>
    /// Write-only stream that packages everything written to it as IDAT chunks of up to <see cref="ChunkSize"/> bytes,
    /// so the compressed image never has to be held in memory as a whole.
    /// </summary>
    private sealed class IdatChunkStream(Stream output) : Stream
    {
        private const int ChunkSize = 256 * 1024;

        private readonly byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        private int count;
        private bool disposed;

        public override void Write(ReadOnlySpan<byte> data)
        {
            while (!data.IsEmpty)
            {
                int n = Math.Min(data.Length, ChunkSize - count);
                data[..n].CopyTo(buffer.AsSpan(count));
                count += n;
                data = data[n..];

                if (count == ChunkSize)
                {
                    EmitChunk();
                }
            }
        }

        public override void Write(byte[] data, int offset, int length) => Write(data.AsSpan(offset, length));

        public override void WriteByte(byte value) => Write([value]);

        // zlib may flush mid-stream; chunks are only cut when full or at the end, never on Flush
        public override void Flush() { }

        private void EmitChunk()
        {
            if (count > 0)
            {
                WriteChunk(output, "IDAT"u8, buffer.AsSpan(0, count));
                count = 0;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                EmitChunk();
                ArrayPool<byte>.Shared.Return(buffer);
            }

            base.Dispose(disposing);
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
