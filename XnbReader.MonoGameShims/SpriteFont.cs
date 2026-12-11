using System.Drawing;
using System.Numerics;
using XnbReader.Buffers;

namespace XnbReader.MonoGameShims;

/// <summary>
/// A sprite font as stored in XNB. Owns pooled buffers (texture data, glyph tables), so it is a class rather than a
/// record: value equality and <c>with</c> copies would alias the same buffers and lead to double disposal.
/// </summary>
public sealed class SpriteFont(
    Texture2D texture,
    [HasHeader(true)] MemoryOwner<Rectangle> glyphs,
    [HasHeader(true)] MemoryOwner<Rectangle> cropping,
    [HasHeader(true)] char[] charMap,
    int lineSpacing,
    float spacing,
    [HasHeader(true)] Vector3[] kerning,
    char? defaultCharacter) : IDisposable
{
    public Texture2D Texture { get; } = texture;
    public MemoryOwner<Rectangle> Glyphs { get; } = glyphs;
    public MemoryOwner<Rectangle> Cropping { get; } = cropping;
    public char[] CharMap { get; } = charMap;
    public int LineSpacing { get; } = lineSpacing;
    public float Spacing { get; } = spacing;
    public Vector3[] Kerning { get; } = kerning;
    public char? DefaultCharacter { get; } = defaultCharacter;

    public void Dispose()
    {
        Texture.Dispose();
        Glyphs.Dispose();
        Cropping.Dispose();
    }
}
