using System.Runtime.InteropServices;

namespace XnbReader.Buffers;

public static class BinaryReaderExtensions
{
    extension(BinaryReader reader)
    {
        public T[] ReadUnmanagedArray<T>(int length) where T : unmanaged
        {
            var array = GC.AllocateUninitializedArray<T>(length);
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(array.AsSpan()));

            return array;
        }

        public void ReadUnmanagedArray<T>(Span<T> span) where T : unmanaged
        {
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(span));
        }

        public T ReadUnmanaged<T>() where T : unmanaged
        {
            // read straight into the local's storage: no unsafe pointer or stackalloc needed
            T value = default;
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(new Span<T>(ref value)));

            return value;
        }
    }
}
