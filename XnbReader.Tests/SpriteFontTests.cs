using XnbReader.MonoGameShims;
using XnbReader.StardewValley;
using Xunit;

namespace XnbReader.Tests;

public class SpriteFontTests
{
    /// <summary>
    /// Builds an uncompressed XNB holding a 1x1 sprite font whose texture uses <paramref name="textureFormat"/>,
    /// with the given XNB format version (4 = XNA 3.1, i.e. legacy surface-format numbering).
    /// </summary>
    private static byte[] BuildSpriteFontXnb(byte formatVersion, int textureFormat)
    {
        using var body = new MemoryStream();
        using (var w = new BinaryWriter(body, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write7BitEncodedInt(1); // reader count
            w.Write("Microsoft.Xna.Framework.Content.SpriteFontReader");
            w.Write(0);
            w.Write7BitEncodedInt(0); // shared resources
            w.Write7BitEncodedInt(1); // root object marker

            // texture
            w.Write7BitEncodedInt(1);
            w.Write(textureFormat);
            w.Write(1); // width
            w.Write(1); // height
            w.Write(1); // levels
            w.Write(4);
            w.Write(new byte[] { 10, 20, 30, 255 });

            // glyphs, cropping: one 16-byte rectangle each
            for (int i = 0; i < 2; i++)
            {
                w.Write7BitEncodedInt(1);
                w.Write(1);
                w.Write(new byte[16]);
            }

            // char map
            w.Write7BitEncodedInt(1);
            w.Write(1);
            w.Write('A');

            w.Write(12);   // line spacing
            w.Write(1.5f); // spacing

            // kerning: one Vector3
            w.Write7BitEncodedInt(1);
            w.Write(1);
            w.Write(new byte[12]);

            w.Write(false); // no default character
        }

        byte[] bodyBytes = body.ToArray();

        using var file = new MemoryStream();
        using (var w = new BinaryWriter(file))
        {
            w.Write("XNBw"u8);
            w.Write(formatVersion);
            w.Write((byte)0);
            w.Write(10 + bodyBytes.Length);
            w.Write(bodyBytes);
            return file.ToArray();
        }
    }

    [Fact]
    public void Read_LegacyFile_PassesLegacyFlagToNestedTexture()
    {
        // In XNA 3.1 numbering 1 is Color; in 4.0 numbering 1 is Bgr565. The nested texture reader used to be
        // called without the legacy flag, so it was decoded as Bgr565.
        const int legacyColor = 1;
        using var stream = new XnbStream(new MemoryStream(BuildSpriteFontXnb(formatVersion: 4, legacyColor)));
        using var reader = new ContentReader(stream);

        using var font = Assert.IsType<SpriteFont>(reader.LoadObject());

        Assert.Equal(SurfaceFormat.Color, font.Texture.Format);
        Assert.Equal(['A'], font.CharMap);
        Assert.Equal(12, font.LineSpacing);
        Assert.Null(font.DefaultCharacter);
    }

    [Fact]
    public void Read_CurrentFile_UsesModernFormatNumbering()
    {
        using var stream = new XnbStream(new MemoryStream(BuildSpriteFontXnb(formatVersion: 5, (int)SurfaceFormat.Color)));
        using var reader = new ContentReader(stream);

        using var font = Assert.IsType<SpriteFont>(reader.LoadObject());

        Assert.Equal(SurfaceFormat.Color, font.Texture.Format);
        Assert.Equal(1.5f, font.Spacing);
    }
}
