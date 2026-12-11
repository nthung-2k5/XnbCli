using System.Text.Json.Serialization;
using Serilog;

namespace XnbReader.FileFormat;

public record XnbHeader(char Target, byte FormatVersion, bool HiDef, XnbFlag Flag)
{
    /// <summary>Size of magic + platform + version + flags + file size + decompressed size.</summary>
    internal const int CompressedPrologueSize = 14;

    [JsonIgnore]
    public bool IsLegacy => FormatVersion < 0x5;

    [JsonIgnore]
    public bool Compressed => Flag >= XnbFlag.Lz4;

    /// <summary>
    /// Reads and validates the fixed XNB header (magic, target platform, format version and flags).
    /// </summary>
    /// <exception cref="XnbException">The magic is not "XNB".</exception>
    public static XnbHeader Read(BinaryReader reader)
    {
        string magic = new(reader.ReadChars(3));

        if (magic != "XNB")
        {
            throw new XnbException($"Invalid file magic found, expecting \"XNB\", found \"{magic}\"");
        }

        Log.Debug("Valid XNB magic found!");

        char target = char.ToLower(reader.ReadChar());

        if (PlatformName(target) is { } platform)
        {
            Log.Debug("Target platform: {platform:l}", platform);
        }
        else
        {
            Log.Warning("Invalid target platform {target} found.", target);
        }

        byte formatVersion = reader.ReadByte();

        if (FormatVersionName(formatVersion) is { } version)
        {
            Log.Debug("XNB Format Version: {version:l}", version);
        }
        else
        {
            Log.Warning("XNB Format Version 0x{0:X} unknown.", formatVersion);
        }

        var flag = (XnbFlag)reader.ReadByte();
        bool hidef = (flag & XnbFlag.HiDef) != 0;
        flag &= ~XnbFlag.HiDef;

        Log.Debug("Content: {profile:l}", hidef ? "HiDef" : "Reach");

        if (flag != XnbFlag.Uncompressed)
        {
            Log.Debug("Compressed: {compressed:l}", flag);
        }

        return new XnbHeader(target, formatVersion, hidef, flag);
    }

    private static string? PlatformName(char target) => target switch
    {
        'w' => "Microsoft Windows",
        'm' => "Windows Phone 7",
        'x' => "Xbox 360",
        'a' => "Android",
        'i' => "iOS",
        _ => null
    };

    private static string? FormatVersionName(byte version) => version switch
    {
        0x1 => "XNA Game Studio 1.0",
        0x2 => "XNA Game Studio 2.0",
        0x3 => "XNA Game Studio 3.0",
        0x4 => "XNA Game Studio 3.1",
        0x5 => "XNA Game Studio 4.0",
        _ => null
    };
}
