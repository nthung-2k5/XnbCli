namespace XnbReader.Tests;

/// <summary>
/// Builds minimal, hand-crafted XNB byte streams for testing, without needing a real
/// XNA/MonoGame content pipeline or a real LZX/LZ4 encoder.
/// </summary>
internal static class TestXnbBuilder
{
    public static void Write7BitEncodedInt(this BinaryWriter writer, int value)
    {
        uint v = (uint)value;
        while (v >= 0x80)
        {
            writer.Write((byte)(v | 0x80));
            v >>= 7;
        }

        writer.Write((byte)v);
    }

    /// <summary>
    /// Builds an uncompressed XNB file containing a single root object read by
    /// <c>Microsoft.Xna.Framework.Content.ListReader`1[[System.String, mscorlib]]</c>,
    /// i.e. a <c>List&lt;string&gt;</c>.
    /// </summary>
    public static byte[] BuildUncompressedStringList(byte flagByte, byte formatVersion, params string[] items)
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write7BitEncodedInt(1); // reader count
            writer.Write("Microsoft.Xna.Framework.Content.ListReader`1[[System.String, mscorlib]]");
            writer.Write(0); // reader version
            writer.Write7BitEncodedInt(0); // shared resource count

            writer.Write7BitEncodedInt(1); // root object present marker (discarded by the generated reader)
            writer.Write(items.Length);
            foreach (string item in items)
            {
                writer.Write7BitEncodedInt(1); // non-null marker
                writer.Write(item);
            }
        }

        byte[] bodyBytes = body.ToArray();

        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write('X');
            writer.Write('N');
            writer.Write('B');
            writer.Write('w');
            writer.Write(formatVersion);
            writer.Write(flagByte);
            writer.Write(6 + 4 + bodyBytes.Length); // fileSize: header (6) + fileSize field (4) + body
            writer.Write(bodyBytes);
        }

        return file.ToArray();
    }

    /// <summary>
    /// Same content as <see cref="BuildUncompressedStringList"/>, but LZ4-compressed (flag 0x40).
    /// </summary>
    public static byte[] BuildLz4StringList(params string[] items)
    {
        const int UncompressedPrologueSize = 10; // magic(3) + platform + version + flags + fileSize(4)
        byte[] body = BuildUncompressedStringList(flagByte: 0x00, formatVersion: 5, items)[UncompressedPrologueSize..];

        byte[] compressed = new byte[K4os.Compression.LZ4.LZ4Codec.MaximumOutputSize(body.Length)];
        int compressedLength = K4os.Compression.LZ4.LZ4Codec.Encode(body, compressed);

        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("XNBw"u8);
            writer.Write((byte)5);
            writer.Write((byte)0x40);
            writer.Write(14 + compressedLength); // fileSize: prologue (14) + compressed payload
            writer.Write(body.Length);           // decompressed size
            writer.Write(compressed, 0, compressedLength);
        }

        return file.ToArray();
    }

    /// <summary>
    /// Builds an uncompressed XNB file containing a single root object read by an
    /// unrecognized/bogus reader type, to exercise the "unsupported reader type" path.
    /// </summary>
    public static byte[] BuildUncompressedWithBogusReader(string bogusReaderType)
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write7BitEncodedInt(1);
            writer.Write(bogusReaderType);
            writer.Write(0);
            writer.Write7BitEncodedInt(0);
            writer.Write7BitEncodedInt(1);
        }

        byte[] bodyBytes = body.ToArray();

        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write('X');
            writer.Write('N');
            writer.Write('B');
            writer.Write('w');
            writer.Write((byte)5);
            writer.Write((byte)0);
            writer.Write(6 + 4 + bodyBytes.Length);
            writer.Write(bodyBytes);
        }

        return file.ToArray();
    }
}
