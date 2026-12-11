namespace XnbReader;

/// <summary>
/// Declares a root content type the source generator should emit a reader for on the annotated
/// <c>XnbContentReader</c> subclass.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class XnbReadableAttribute(Type type) : Attribute
{
    public Type Type { get; } = type;

    public bool Reflective { get; set; }

    /// <summary>The XNB reader name to match instead of the one derived from <see cref="Type"/>.</summary>
    public string? ReaderOverride { get; set; }
}
