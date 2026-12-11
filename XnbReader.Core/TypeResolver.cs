using System.Reflection.Metadata;
using Serilog;

namespace XnbReader;

/// <summary>
/// Turns the assembly-qualified reader names stored in XNB files into the short form the generated readers switch on,
/// e.g. <c>DictionaryReader`2[[System.String, mscorlib, ...],[Foo.Bar, Game, ...]]</c> becomes
/// <c>DictionaryReader`2[System.String,Foo.Bar]</c>. Override to remap namespaces before simplifying.
/// </summary>
public class TypeResolver
{
    public static readonly TypeResolver Default = new();

    public virtual string SimplifyType(string type)
    {
        // TypeName (System.Reflection.Metadata) parses generic, nested-generic and assembly-qualified names properly;
        // fall back to "everything before the first comma" for anything it rejects.
        string simple = TypeName.TryParse(type, out var parsed) ? Format(parsed) : type.Split(',')[0].Trim();

        Log.Debug("Type: {simple}", simple);
        return simple;
    }

    private static string Format(TypeName type)
    {
        if (!type.IsConstructedGenericType)
        {
            return type.FullName;
        }

        return $"{type.GetGenericTypeDefinition().FullName}[{string.Join(',', type.GetGenericArguments().Select(Format))}]";
    }
}
