using System.Diagnostics;
using Serilog;
using Spectre.Console;
using Spectre.Console.Cli;
using XnbReader;
using XnbReader.StardewValley;

namespace XnbCli;

public sealed class UnpackCommand : ActionCommand<ActionSettings>
{
    protected override void ProcessFile(string input, string output)
    {
        try
        {
            // ensure that the input file has the right extension
            if (!Path.GetExtension(input).Equals(".xnb", StringComparison.InvariantCultureIgnoreCase))
            {
                return;
            }

            using var stream = new XnbStream(File.OpenRead(input));
            using var reader = new ContentReader(stream, new StardewValleyTypeResolver());

            ExportAction.ExportFile(output, stream.File, reader.LoadObject());
            // log that the file was saved
            Log.Information("Output file saved: {output:l}", output);

            // increase success count
            Interlocked.Increment(ref Success);
        }
        catch (Exception e)
        {
            // one bad file must not stop the batch; --debug prints the full exception
            ReportFailure(input, e);
        }
    }
}

/// <summary>Placeholder until packing is implemented; hidden from help and fails cleanly instead of crashing.</summary>
public sealed class PackCommand : ActionCommand<ActionSettings>
{
    public override int Execute(CommandContext context, ActionSettings settings, CancellationToken cancellationToken)
    {
        AnsiConsole.MarkupLine("[red]Packing XNB files is not supported yet.[/]");
        return 1;
    }

    protected override void ProcessFile(string input, string output) => throw new UnreachableException();
}

public sealed class ListCommand : ActionCommand<ActionSettings>
{
    protected override void ProcessFiles(string input, string? output)
    {
        if (File.Exists(input))
        {
            // call the function
            ProcessFile(input, string.Empty);
        }
        else
        {
            foreach (string file in Directory.EnumerateFiles(input, "*.xnb", SearchOption.AllDirectories))
            {
                ProcessFile(file, string.Empty);
            }
        }

        var dir = Directory.CreateDirectory(output ?? ".");
        string readersFile = Path.Combine(dir.FullName, "readers.txt");
        File.WriteAllLines(readersFile, readers);
        Console.WriteLine("Readers written to {0}", readersFile);
    }

    protected override void ProcessFile(string input, string output)
    {
        try
        {
            using var stream = new XnbStream(File.OpenRead(input));
            // load the XNB and get the reader from it
            string reader = stream.File.Readers[0].Type;
            readers.Add(reader);

            Log.Information("Reader for file {filename}: {reader:l}", Path.GetFileName(input), reader);
            Interlocked.Increment(ref Success);
        }
        catch (Exception e)
        {
            ReportFailure(input, e);
        }
    }

    private readonly HashSet<string> readers = [];
}
