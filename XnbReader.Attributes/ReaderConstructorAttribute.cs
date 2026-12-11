namespace XnbReader;

/// <summary>Selects the constructor the generated reader should call when a type has several.</summary>
[AttributeUsage(AttributeTargets.Constructor)]
public sealed class ReaderConstructorAttribute : Attribute;
