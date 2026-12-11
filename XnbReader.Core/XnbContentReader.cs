using System.Runtime.InteropServices;
using Serilog;
using XnbReader.Buffers;

namespace XnbReader;

public abstract class XnbContentReader(XnbStream stream, TypeResolver resolver) : BinaryReader(stream)
{
    /// <summary>Implemented by the source generator: reads the root object for the given simplified reader name.</summary>
    protected abstract object Read(string readerType);

    /// <summary>Whether the file uses a pre XNA 4.0 layout; passed to <see cref="ICustomReader{T}"/> implementations.</summary>
    protected bool IsLegacy => stream.File.Header.IsLegacy;

    /// <summary>
    /// Reads the root content object. The result is cached, so calling this again returns the same instance.
    /// Legacy (pre XNA 4.0) layouts are selected from the file's own header.
    /// </summary>
    public object LoadObject()
    {
        if (content is null)
        {
            content = Read(resolver.SimplifyType(stream.File.Readers[0].Type));
            Log.Information("Successfully read XNB file!");
        }

        return content;
    }

    // Instance wrappers so generated code can call these unqualified; the logic lives in BinaryReaderExtensions.
    protected T[] ReadUnmanagedArray<T>() where T : unmanaged => this.ReadUnmanagedArray<T>(ReadInt32());

    protected T ReadUnmanaged<T>() where T : unmanaged => BinaryReaderExtensions.ReadUnmanaged<T>(this);

    protected MemoryOwner<T> ReadMemoryOwner<T>() where T : unmanaged
    {
        int length = ReadInt32();
        var memory = MemoryOwner<T>.Allocate(length);

        BaseStream.ReadExactly(MemoryMarshal.AsBytes(memory.Span));

        return memory;
    }

    public override char[] ReadChars(int count)
    {
        char[] array = GC.AllocateUninitializedArray<char>(count);
        Span<char> remaining = array;

        while (!remaining.IsEmpty)
        {
            int readLength = Read(remaining);
            if (readLength == 0)
            {
                throw new EndOfStreamException();
            }

            remaining = remaining[readLength..];
        }

        return array;
    }

    private object? content;
}
