using System.Text.Encodings.Web;
using System.Text.Json;
using Serilog;
using XnbCli.TextureHelper;
using XnbReader.FileFormat;
using XnbReader.MonoGameShims;

namespace XnbCli;

/// <summary>
/// Content that is written to its own side-car file (PNG, CSO, ...) instead of being inlined into the JSON.
/// Adding a case here makes every switch over <see cref="ExternalResource"/> non-exhaustive until it is handled.
/// </summary>
public union ExternalResource(Texture2D, SpriteFont, Effect, TBin, BmFont);

/// <summary>What gets written to the JSON file: the XNB prologue plus the (possibly substituted) content.</summary>
public record XnbDocument(XnbHeader Header, XnbTypeReader[] Readers, object Content);

public static class ExportAction
{
    /// <summary>
    /// Writes <paramref name="content"/> as JSON to <paramref name="filename"/>, moving textures, effects and other
    /// binary resources into side-car files. Takes ownership of <paramref name="content"/> and disposes it.
    /// </summary>
    public static void ExportFile(string filename, XnbFile file, object content)
    {
        ArgumentNullException.ThrowIfNull(content);

        try
        {
            string dirPath = Path.GetDirectoryName(filename)!;

            if (!string.IsNullOrEmpty(dirPath))
            {
                Directory.CreateDirectory(dirPath);
            }

            if (TryGetExternalResource(content, out var resource))
            {
                content = ExportExternalResource(filename, resource);
            }

            using var json = File.Create(filename);
            using var utf8Json = new Utf8JsonWriter(json, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

            JsonSerializer.Serialize(utf8Json, new XnbDocument(file.Header, file.Readers, content), JsonContextForXnbReader.Default.XnbDocument);
        }
        finally
        {
            // pooled buffers (textures, glyph tables) go back to the pool even if writing failed
            (content as IDisposable)?.Dispose();
        }
    }

    private static bool TryGetExternalResource(object content, out ExternalResource resource)
    {
        switch (content)
        {
            case Texture2D tex: resource = tex; return true;
            case SpriteFont font: resource = font; return true;
            case Effect effect: resource = effect; return true;
            case TBin tbin: resource = tbin; return true;
            case BmFont bmFont: resource = bmFont; return true;
            default: resource = default; return false;
        }
    }

    /// <summary>
    /// Writes <paramref name="resource"/> next to <paramref name="filename"/> and returns what the JSON should
    /// reference instead: the side-car file name, or an <see cref="ExternalSpriteFont"/> for sprite fonts.
    /// </summary>
    private static object ExportExternalResource(string filename, ExternalResource resource)
    {
        Log.Information("Exporting {content} ...", resource.Value!.GetType().Name);

        // exhaustive: no default arm, the compiler checks every union case is handled
        string outputFilename = Path.ChangeExtension(filename, resource switch
        {
            Texture2D or SpriteFont => "png",
            Effect => "cso",
            TBin => "tbin",
            BmFont => "xml",
        });

        switch (resource)
        {
            case Texture2D tex:
                ExportTextureAndDispose(tex, outputFilename);
                break;
            case SpriteFont spr:
                ExportTextureAndDispose(spr.Texture, outputFilename);
                return new ExternalSpriteFont(spr, Path.GetFileName(outputFilename));
            case Effect eff:
                File.WriteAllBytes(outputFilename, eff.Data);
                break;
            case TBin tbin:
                File.WriteAllBytes(outputFilename, tbin.Data);
                break;
            case BmFont font:
                File.WriteAllText(outputFilename, font.Xml);
                break;
        }

        return Path.GetFileName(outputFilename);
    }

    private static void ExportTextureAndDispose(Texture2D tex, string outputFilename)
    {
        using (var stream = File.Create(outputFilename))
        {
            tex.WriteTo(stream);
        }

        tex.Dispose();
    }
}
