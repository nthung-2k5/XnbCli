using System.Drawing;
using System.Numerics;
using XnbReader.Buffers;
using XnbReader.MonoGameShims;

namespace XnbCli.TextureHelper;

/// <summary>
/// JSON-facing view of a <see cref="SpriteFont"/> whose texture was exported to <see cref="Texture"/> (a file name).
/// Takes over the font's glyph buffers and returns them to the pool on dispose.
/// </summary>
public sealed class ExternalSpriteFont(SpriteFont spriteFont, string texture) : IDisposable
{
    // declaration order is the JSON property order
    public string Texture { get; } = texture;
    public MemoryOwner<Rectangle> Glyphs { get; } = spriteFont.Glyphs;
    public MemoryOwner<Rectangle> Cropping { get; } = spriteFont.Cropping;
    public char[] CharMap { get; } = spriteFont.CharMap;
    public int LineSpacing { get; } = spriteFont.LineSpacing;
    public float Spacing { get; } = spriteFont.Spacing;
    public Vector3[] Kerning { get; } = spriteFont.Kerning;
    public char? DefaultCharacter { get; } = spriteFont.DefaultCharacter;

    public void Dispose()
    {
        Glyphs.Dispose();
        Cropping.Dispose();
    }
}
