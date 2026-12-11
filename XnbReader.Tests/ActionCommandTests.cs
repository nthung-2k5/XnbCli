using System.Collections.Concurrent;
using Serilog.Events;
using XnbCli;
using Xunit;

namespace XnbReader.Tests;

/// <summary>
/// Test-only command that records every (input, output) pair passed to ProcessFile
/// instead of actually reading/writing XNB content, so the base class's directory
/// walking / output-path logic can be tested in isolation (including under the
/// parallel fan-out, since ConcurrentBag is safe to add to from multiple threads).
/// </summary>
file sealed class RecordingCommand : ActionCommand<ActionSettings>
{
    public readonly ConcurrentBag<(string Input, string Output)> Calls = [];

    public void RunProcessFiles(string input, string? output) => ProcessFiles(input, output);

    protected override void ProcessFile(string input, string output) => Calls.Add((input, output));
}

public class ActionCommandTests : IDisposable
{
    private readonly string tempDir = Directory.CreateTempSubdirectory("xnbcli-tests-").FullName;

    public void Dispose() => Directory.Delete(tempDir, recursive: true);

    [Fact]
    public void ProcessFiles_SingleFile_NoOutput_SwapsExtensionNextToInput()
    {
        string input = Path.Combine(tempDir, "a.xnb");
        File.WriteAllBytes(input, [1]);

        var command = new RecordingCommand();
        command.RunProcessFiles(input, null);

        var call = Assert.Single(command.Calls);
        Assert.Equal(input, call.Input);
        Assert.Equal(Path.Combine(tempDir, "a.json"), call.Output);
    }

    [Fact]
    public void ProcessFiles_SingleFile_OutputIsDirectory_PlacesFileInsideIt()
    {
        string input = Path.Combine(tempDir, "a.xnb");
        File.WriteAllBytes(input, [1]);
        string outDir = Path.Combine(tempDir, "out");
        Directory.CreateDirectory(outDir);

        var command = new RecordingCommand();
        command.RunProcessFiles(input, outDir);

        var call = Assert.Single(command.Calls);
        Assert.Equal(Path.Combine(outDir, "a.json"), call.Output);
    }

    [Fact]
    public void ProcessFiles_Directory_NoOutput_WritesInPlaceMirroringStructure()
    {
        string inDir = Path.Combine(tempDir, "in");
        Directory.CreateDirectory(Path.Combine(inDir, "sub"));
        File.WriteAllBytes(Path.Combine(inDir, "a.xnb"), [1]);
        File.WriteAllBytes(Path.Combine(inDir, "sub", "b.xnb"), [1]);

        var command = new RecordingCommand();
        command.RunProcessFiles(inDir, null);

        var outputs = command.Calls.Select(c => c.Output).OrderBy(o => o).ToArray();
        Assert.Equal(2, outputs.Length);
        Assert.Contains(Path.Combine(inDir, "a.json"), outputs);
        Assert.Contains(Path.Combine(inDir, "sub", "b.json"), outputs);
    }

    [Fact]
    public void ProcessFiles_Directory_ExplicitOutput_MirrorsStructureUnderOutput()
    {
        string inDir = Path.Combine(tempDir, "in");
        string outDir = Path.Combine(tempDir, "out");
        Directory.CreateDirectory(Path.Combine(inDir, "sub"));
        File.WriteAllBytes(Path.Combine(inDir, "a.xnb"), [1]);
        File.WriteAllBytes(Path.Combine(inDir, "sub", "b.xnb"), [1]);

        var command = new RecordingCommand();
        command.RunProcessFiles(inDir, outDir);

        var outputs = command.Calls.Select(c => c.Output).OrderBy(o => o).ToArray();
        Assert.Equal(2, outputs.Length);
        Assert.Contains(Path.Combine(outDir, "a.json"), outputs);
        Assert.Contains(Path.Combine(outDir, "sub", "b.json"), outputs);
    }

    [Theory]
    [InlineData(false, false, LogEventLevel.Information)]
    [InlineData(true, false, LogEventLevel.Debug)]
    [InlineData(false, true, LogEventLevel.Error)]
    public void Settings_LogLevel_FollowsFlags(bool debug, bool errors, LogEventLevel expected)
    {
        var settings = new ActionSettings { Input = tempDir, Debug = debug, Errors = errors };

        Assert.Equal(expected, settings.LogLevel);
        Assert.True(settings.Validate().Successful);
    }

    [Fact]
    public void Settings_DebugAndErrorsTogether_IsRejected()
    {
        var settings = new ActionSettings { Input = tempDir, Debug = true, Errors = true };

        Assert.False(settings.Validate().Successful);
    }

    [Fact]
    public void ProcessFiles_Directory_MatchesExtensionsCaseInsensitivelyAndExactly()
    {
        string inDir = Path.Combine(tempDir, "in");
        Directory.CreateDirectory(inDir);
        File.WriteAllBytes(Path.Combine(inDir, "upper.XNB"), [1]);
        File.WriteAllBytes(Path.Combine(inDir, "data.Json"), [1]);
        File.WriteAllBytes(Path.Combine(inDir, "notes.notjson"), [1]); // used to match EndsWith("json")
        File.WriteAllBytes(Path.Combine(inDir, "readme.txt"), [1]);

        var command = new RecordingCommand();
        command.RunProcessFiles(inDir, Path.Combine(tempDir, "out"));

        var inputs = command.Calls.Select(c => Path.GetFileName(c.Input)).Order().ToArray();
        Assert.Equal(["data.Json", "upper.XNB"], inputs);
    }

    [Fact]
    public void ProcessFiles_LargeDirectory_ProcessesEveryFileExactlyOnce()
    {
        string inDir = Path.Combine(tempDir, "in");
        Directory.CreateDirectory(inDir);
        for (int i = 0; i < 64; i++)
        {
            File.WriteAllBytes(Path.Combine(inDir, $"f{i}.xnb"), [1]);
        }

        var command = new RecordingCommand();
        command.RunProcessFiles(inDir, Path.Combine(tempDir, "out"));

        Assert.Equal(64, command.Calls.Count);
        Assert.Equal(64, command.Calls.Select(c => c.Input).Distinct().Count());
    }
}
