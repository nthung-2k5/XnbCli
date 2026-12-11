using System.Reflection;
using XnbCli;
using XnbReader.MonoGameShims;
using XnbReader.StardewValley;
using Xunit;

namespace XnbReader.Tests;

/// <summary>
/// The types ContentReader can read (<see cref="XnbReadableAttribute"/>) and the types the CLI can write
/// (<see cref="JsonContextForXnbReader"/>) are declared in two separate attribute lists that source generators cannot
/// share, so this guards against adding a readable type that then fails at export time.
/// </summary>
public class ReadableTypesSyncTests
{
    // exported to side-car files by ExportAction (the ExternalResource union), never serialized directly
    private static readonly HashSet<Type> ExternalResourceTypes = [typeof(Texture2D), typeof(SpriteFont), typeof(Effect), typeof(TBin), typeof(BmFont)];

    public static TheoryData<Type> ReadableTypes()
    {
        var data = new TheoryData<Type>();

        foreach (var attribute in typeof(ContentReader).GetCustomAttributes<XnbReadableAttribute>())
        {
            data.Add(attribute.Type);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ReadableTypes))]
    public void EveryReadableType_IsExportable(Type type)
    {
        if (ExternalResourceTypes.Contains(type))
        {
            return;
        }

        Assert.True(JsonContextForXnbReader.Default.GetTypeInfo(type) is not null, $"Add [JsonSerializable(typeof({type.Name}))] to {nameof(JsonContextForXnbReader)}.");
    }
}
