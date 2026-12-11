using System.Text;
using Serilog;
using XnbReader.Decoder;
using XnbReader.FileFormat;

namespace XnbReader;

public sealed class XnbStream: Stream
{
    private Stream innerStream;

    /// <summary>
    /// Parses the XNB header and type-reader table, leaving the stream positioned at the content.
    /// Takes ownership of <paramref name="stream"/>, which is disposed even if parsing fails.
    /// </summary>
    public XnbStream(Stream stream)
    {
        innerStream = stream;

        try
        {
            File = Load();
        }
        catch
        {
            innerStream.Dispose();
            throw;
        }

        Length = innerStream.CanSeek ? innerStream.Position : 0;
    }
    
    public XnbFile File { get; }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = innerStream.Read(buffer, offset, count);
        position += read;
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        int read = innerStream.Read(buffer);
        position += read;
        return read;
    }

    public override int ReadByte()
    {
        int value = innerStream.ReadByte();
        if (value >= 0)
        {
            position++;
        }

        return value;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    
    public override void Flush() => throw new NotSupportedException();

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => innerStream.Length - field;

    public override long Position
    {
        get => position;
        set => throw new NotSupportedException();
    }

    private long position;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
        {
            return;
        }
        
        innerStream.Dispose();
    }

    private XnbFile Load()
    {
        using var reader = new BinaryReader(innerStream, Encoding.UTF8, leaveOpen: true);

        if (innerStream is FileStream fileStream)
        {
            Log.Information("Reading file {filename:l}...", fileStream.Name);
        }

        var header = XnbHeader.Read(reader);
        Log.Information("XNB file validated successfully!");

        int fileSize = reader.ReadInt32();

        if (fileSize != innerStream.Length)
        {
            throw new XnbException("XNB file has been truncated!");
        }

        Log.Debug("File size: {fileSize} bytes.", fileSize);

        if (!header.Compressed)
        {
            return new XnbFile(header, ReadTypeReaders(reader));
        }

        int decompressedSize = reader.ReadInt32();
        Log.Debug("Uncompressed size: {decompressedSize} bytes.", decompressedSize);

        var decompressed = XnbDecompressor.Open(innerStream, header.Flag, fileSize, decompressedSize);

        // from here on we read the decompressed content; the compressed source is no longer needed
        innerStream.Dispose();
        innerStream = decompressed;

        using var contentReader = new BinaryReader(innerStream, Encoding.UTF8, leaveOpen: true);
        return new XnbFile(header, ReadTypeReaders(contentReader));
    }

    private static XnbTypeReader[] ReadTypeReaders(BinaryReader reader)
    {
        int count = reader.Read7BitEncodedInt();
        Log.Debug("Readers: {count}", count);

        var readers = new XnbTypeReader[count];

        for (int i = 0; i < count; i++)
        {
            readers[i] = new XnbTypeReader(reader.ReadString(), reader.ReadInt32());
        }

        int shared = reader.Read7BitEncodedInt();
        Log.Debug("Shared Resources: {shared}", shared);

        // don't accept shared resources since SDV XNB files don't have any
        if (shared != 0)
        {
            throw new XnbException($"Unexpected ({shared}) shared resources.");
        }

        return readers;
    }
}
