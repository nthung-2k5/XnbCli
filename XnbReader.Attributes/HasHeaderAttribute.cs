namespace XnbReader;

/// <summary>
/// Overrides whether a member is preceded by the 7-bit type-reader index (the null/type marker XNB writes for
/// reference types). By default the generator infers it from whether the member type is a reference type.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class HasHeaderAttribute(bool required) : Attribute
{
    public bool Required { get; } = required;
}
