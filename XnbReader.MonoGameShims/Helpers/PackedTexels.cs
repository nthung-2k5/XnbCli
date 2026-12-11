using System.Numerics;
using System.Runtime.InteropServices;

namespace XnbReader.MonoGameShims.Helpers;

/// <summary>An 8-bit-per-channel RGBA pixel, laid out R, G, B, A in memory (the PNG/Color byte order).</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct Rgba32(byte R, byte G, byte B, byte A)
{
    private static readonly Vector4 MaxBytes = new(255f);
    private static readonly Vector4 Half = new(0.5f);

    /// <summary>Packs a [0, 1] vector: each channel is scaled to 0..255, rounded half up and clamped.</summary>
    public static Rgba32 FromVector4(Vector4 vector)
    {
        vector = Vector4.Clamp((vector * MaxBytes) + Half, Vector4.Zero, MaxBytes);
        return new Rgba32((byte)vector.X, (byte)vector.Y, (byte)vector.Z, (byte)vector.W);
    }

    /// <summary>Packs a signed [-1, 1] vector by first mapping it onto [0, 1].</summary>
    public static Rgba32 FromSignedVector4(Vector4 vector) => FromVector4((vector + Vector4.One) / 2f);
}

/// <summary>An XNA packed texel format that can be expanded to <see cref="Rgba32"/>.</summary>
internal interface IPackedTexel
{
    Rgba32 ToRgba32();
}

internal static class PackedTexels
{
    /// <summary>Expands packed <typeparamref name="TTexel"/> values in <paramref name="source"/> into RGBA32 bytes.</summary>
    /// <remarks>
    /// Generic over a struct constraint rather than taking a delegate, so the JIT emits a specialized, inlinable
    /// loop per texel format.
    /// </remarks>
    public static void ToRgba32<TTexel>(ReadOnlySpan<byte> source, Span<byte> destination) where TTexel : unmanaged, IPackedTexel
    {
        var texels = MemoryMarshal.Cast<byte, TTexel>(source);
        var pixels = MemoryMarshal.Cast<byte, Rgba32>(destination);

        for (int i = 0; i < texels.Length; i++)
        {
            pixels[i] = texels[i].ToRgba32();
        }
    }
}

// Bit layouts follow XNA's PackedVector types: the first-named channel sits in the most significant bits for the
// Bgr/Bgra formats, and in the least significant bits for the Rg/Rgba formats.

// Texel structs are reinterpreted directly from file bytes, so they use explicit sequential fields rather than
// primary-constructor parameters, whose generated field order is not guaranteed.
[StructLayout(LayoutKind.Sequential)]
internal readonly struct Bgr565Texel : IPackedTexel
{
    private readonly ushort packed;

    public Rgba32 ToRgba32() => Rgba32.FromVector4(new Vector4(
        ((packed >> 11) & 0x1F) * (1f / 31f),
        ((packed >> 5) & 0x3F) * (1f / 63f),
        (packed & 0x1F) * (1f / 31f),
        1f));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Bgra5551Texel : IPackedTexel
{
    private readonly ushort packed;

    public Rgba32 ToRgba32() => Rgba32.FromVector4(new Vector4(
        ((packed >> 10) & 0x1F) / 31f,
        ((packed >> 5) & 0x1F) / 31f,
        (packed & 0x1F) / 31f,
        (packed >> 15) & 0x01));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Bgra4444Texel : IPackedTexel
{
    private readonly ushort packed;

    private const float Max = 1f / 15f;

    public Rgba32 ToRgba32() => Rgba32.FromVector4(new Vector4(
        ((packed >> 8) & 0x0F) * Max,
        ((packed >> 4) & 0x0F) * Max,
        (packed & 0x0F) * Max,
        ((packed >> 12) & 0x0F) * Max));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct NormalizedByte2Texel : IPackedTexel
{
    private readonly ushort packed;

    public Rgba32 ToRgba32()
    {
        var xy = (new Vector2((sbyte)(packed & 0xFF) / 127f, (sbyte)((packed >> 8) & 0xFF) / 127f) + Vector2.One) / 2f;
        return Rgba32.FromVector4(new Vector4(xy, 0f, 1f));
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct NormalizedByte4Texel : IPackedTexel
{
    private readonly uint packed;

    public Rgba32 ToRgba32() => Rgba32.FromSignedVector4(new Vector4(
        (sbyte)(packed & 0xFF) / 127f,
        (sbyte)((packed >> 8) & 0xFF) / 127f,
        (sbyte)((packed >> 16) & 0xFF) / 127f,
        (sbyte)((packed >> 24) & 0xFF) / 127f));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Rgba1010102Texel : IPackedTexel
{
    private readonly uint packed;

    private static readonly Vector4 Multiplier = new(1023f, 1023f, 1023f, 3f);

    public Rgba32 ToRgba32() => Rgba32.FromVector4(new Vector4(
        packed & 0x03FF,
        (packed >> 10) & 0x03FF,
        (packed >> 20) & 0x03FF,
        (packed >> 30) & 0x03) / Multiplier);
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Rg32Texel : IPackedTexel
{
    private readonly uint packed;

    public Rgba32 ToRgba32()
    {
        var xy = new Vector2(packed & 0xFFFF, (packed >> 16) & 0xFFFF) / 65535f;
        return Rgba32.FromVector4(new Vector4(xy, 0f, 1f));
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Rgba64Texel : IPackedTexel
{
    private readonly ushort r;
    private readonly ushort g;
    private readonly ushort b;
    private readonly ushort a;

    // exact integer 16 -> 8 bit rounding, avoids going through float
    private static byte To8Bit(ushort component) => (byte)(((component * 255) + 32895) >> 16);

    public Rgba32 ToRgba32() => new(To8Bit(r), To8Bit(g), To8Bit(b), To8Bit(a));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Alpha8Texel : IPackedTexel
{
    private readonly byte alpha;

    public Rgba32 ToRgba32() => new(0, 0, 0, alpha);
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct SingleTexel : IPackedTexel
{
    private readonly float value;

    public Rgba32 ToRgba32() => Rgba32.FromVector4(new Vector4(value, value, value, 1f));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Vector2Texel : IPackedTexel
{
    private readonly Vector2 value;

    public Rgba32 ToRgba32() => Rgba32.FromVector4(new Vector4(value, 1f, 1f));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Vector4Texel : IPackedTexel
{
    private readonly Vector4 value;

    public Rgba32 ToRgba32() => Rgba32.FromVector4(value);
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct HalfSingleTexel : IPackedTexel
{
    private readonly Half value;

    public Rgba32 ToRgba32() => Rgba32.FromVector4(new Vector4(((float)value + 1f) / 2f, 0f, 0f, 1f));
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct HalfVector2Texel : IPackedTexel
{
    private readonly Half x;
    private readonly Half y;

    public Rgba32 ToRgba32()
    {
        var xy = (new Vector2((float)x, (float)y) + Vector2.One) / 2f;
        return Rgba32.FromVector4(new Vector4(xy, 0f, 1f));
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct HalfVector4Texel : IPackedTexel
{
    private readonly Half x;
    private readonly Half y;
    private readonly Half z;
    private readonly Half w;

    public Rgba32 ToRgba32() => Rgba32.FromSignedVector4(new Vector4((float)x, (float)y, (float)z, (float)w));
}
