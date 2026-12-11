; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
XNBSERI001 | GenerateXnbReadable | Error | XnbReadable type must be partial
XNBSERI002 | GenerateXnbReadable | Error | XnbReadable type does not inherit XnbContentReader
XNBSERI003 | GenerateXnbReadable | Error | Require [ReaderConstructor] when exists multiple constructors
XNBSERI004 | GenerateXnbReadable | Error | [ReaderConstructor] exists in multiple constructors
XNBSERI005 | GenerateXnbReadable | Error | Unsupported collection in class
XNBSERI008 | GenerateXnbReadable | Warning | Unmanaged struct shouldn't inherit ICustomReader
XNBSERI009 | GenerateXnbReadable | Warning | Unmanaged struct shouldn't annotate [ReaderConstructor]
