namespace XnbReader.FileFormat;

/// <summary>The parsed, immutable XNB prologue: header and type-reader table. Content is read separately.</summary>
public record XnbFile(XnbHeader Header, XnbTypeReader[] Readers);
