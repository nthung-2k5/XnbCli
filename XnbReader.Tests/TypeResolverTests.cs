using XnbReader.StardewValley;
using Xunit;

namespace XnbReader.Tests;

public class TypeResolverTests
{
    private readonly TypeResolver resolver = new();

    [Fact]
    public void SimplifyType_NonGenericType_ReturnsUnchanged()
    {
        Assert.Equal("Foo.Bar", resolver.SimplifyType("Foo.Bar"));
    }

    [Fact]
    public void SimplifyType_StripsAssemblyQualifiers()
    {
        Assert.Equal("Foo.Bar", resolver.SimplifyType("Foo.Bar, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=abc"));
    }

    [Fact]
    public void SimplifyType_SingleGenericArgument_StripsAssemblyQualifiers()
    {
        string input = "Microsoft.Xna.Framework.Content.ListReader`1[[System.String, mscorlib, Version=4.0.0.0]], Microsoft.Xna.Framework, Version=4.0.0.0";

        Assert.Equal("Microsoft.Xna.Framework.Content.ListReader`1[System.String]", resolver.SimplifyType(input));
    }

    [Fact]
    public void SimplifyType_TwoGenericArguments_StripsAssemblyQualifiersFromBoth()
    {
        string input = "Microsoft.Xna.Framework.Content.DictionaryReader`2[[System.String, mscorlib],[System.Int32, mscorlib]], Microsoft.Xna.Framework";

        Assert.Equal("Microsoft.Xna.Framework.Content.DictionaryReader`2[System.String,System.Int32]", resolver.SimplifyType(input));
    }

    [Fact]
    public void SimplifyType_NestedGenericArgument_IsSimplifiedRecursively()
    {
        // the old regex-based parser mangled nested generic arguments
        string input = "Microsoft.Xna.Framework.Content.ListReader`1[[System.Collections.Generic.List`1[[System.String, mscorlib]], mscorlib]], Microsoft.Xna.Framework";

        Assert.Equal("Microsoft.Xna.Framework.Content.ListReader`1[System.Collections.Generic.List`1[System.String]]", resolver.SimplifyType(input));
    }

    [Fact]
    public void SimplifyType_RealStardewReaderName_MatchesGeneratedCaseLabel()
    {
        var svResolver = new StardewValleyTypeResolver();
        string input = "Microsoft.Xna.Framework.Content.DictionaryReader`2[[System.String, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089],[StardewValley.GameData.Crops.CropData, StardewValley.GameData, Version=1.6.0.24079, Culture=neutral, PublicKeyToken=null]]";

        Assert.Equal("Microsoft.Xna.Framework.Content.DictionaryReader`2[System.String,XnbReader.StardewValley.Crops.CropData]", svResolver.SimplifyType(input));
    }

    [Fact]
    public void SimplifyType_Unparseable_FallsBackToTextBeforeFirstComma()
    {
        Assert.Equal("Not[A Valid", resolver.SimplifyType("Not[A Valid, Type"));
    }

    [Fact]
    public void StardewValleyTypeResolver_RemapsGameDataNamespace()
    {
        var svResolver = new StardewValleyTypeResolver();

        Assert.Equal("XnbReader.StardewValley.ObjectData", svResolver.SimplifyType("StardewValley.GameData.ObjectData, Stardew Valley"));
    }
}
