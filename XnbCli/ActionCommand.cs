using System.ComponentModel;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.SystemConsole.Themes;
using Spectre.Console;
using Spectre.Console.Cli;

namespace XnbCli;

public class ActionSettings : CommandSettings
{
    [CommandArgument(0, "<input>")]
    [Description("Input file or folder")]
    public required string Input { get; set; }

    [CommandArgument(1, "[output]")]
    [Description("Output file or folder")]
    public string? Output { get; set; }

    [CommandOption("--debug")]
    [Description("Enables debug verbose printing")]
    public bool Debug { get; set; }

    [CommandOption("--errors")]
    [Description("Only prints error messages")]
    public bool Errors { get; set; }

    public override ValidationResult Validate()
    {
        if (Debug && Errors)
        {
            return ValidationResult.Error("--debug and --errors cannot be used together");
        }

        return File.Exists(Input) || Directory.Exists(Input)
            ? ValidationResult.Success()
            : ValidationResult.Error($"Input file or folder not found: {Input}");
    }

    public LogEventLevel LogLevel => Errors ? LogEventLevel.Error : Debug ? LogEventLevel.Debug : LogEventLevel.Information;
}

public abstract class ActionCommand<TSettings> : Command<TSettings> where TSettings : ActionSettings
{
    // plain fields (not properties) so derived commands can update them atomically
    // with Interlocked when ProcessFile runs concurrently across files
    protected int Failed;
    protected int Success;

    /// <summary>Whether failures should be logged with their full stack trace (set by <c>--debug</c>).</summary>
    protected bool Verbose { get; private set; }

    // C# 15 collection-expression arguments: the comparer goes straight into the HashSet constructor
    private static readonly HashSet<string> SupportedExtensions = [with(StringComparer.OrdinalIgnoreCase), ".xnb", ".json"];

    public override int Execute(CommandContext context, TSettings settings, CancellationToken cancellationToken)
    {
        var themes = new AnsiConsoleTheme(new Dictionary<ConsoleThemeStyle, string>
        {
            [ConsoleThemeStyle.Text] = "\x1b[38;5;0015m",
            [ConsoleThemeStyle.SecondaryText] = "\x1b[38;5;0007m",
            [ConsoleThemeStyle.TertiaryText] = "\x1b[38;5;0008m",
            [ConsoleThemeStyle.Invalid] = "\x1b[38;5;0011m",
            [ConsoleThemeStyle.Null] = "\x1b[38;5;0027m",
            [ConsoleThemeStyle.Name] = "\x1b[38;5;0007m",
            [ConsoleThemeStyle.String] = "\x1b[38;5;0045m",
            [ConsoleThemeStyle.Number] = "\x1b[38;5;0200m",
            [ConsoleThemeStyle.Boolean] = "\x1b[38;5;0027m",
            [ConsoleThemeStyle.Scalar] = "\x1b[38;5;0085m",
            [ConsoleThemeStyle.LevelVerbose] = "\x1b[38;5;0007m",
            [ConsoleThemeStyle.LevelDebug] = "\x1b[35;1m",
            [ConsoleThemeStyle.LevelInformation] = "\x1b[34;1m",
            [ConsoleThemeStyle.LevelWarning] = "\x1b[38;5;0011m",
            [ConsoleThemeStyle.LevelError] = "\x1b[31;1m",
            [ConsoleThemeStyle.LevelFatal] = "\x1b[38;5;1m"
        });

        // The level must be set on the logger, not as the sink's restrictedToMinimumLevel: that argument only
        // ever raises the bar, so passing Information there silently swallowed every --debug message.
        Log.Logger = new LoggerConfiguration()
                     .MinimumLevel.Is(settings.LogLevel)
                     .WriteTo.Console(outputTemplate: "[{Level}] {Message}{NewLine}{Exception}", theme: themes)
                     .CreateLogger();

        Verbose = settings.Debug;

        try
        {
            ProcessFiles(settings.Input, settings.Output);
        }
        finally
        {
            Log.CloseAndFlush();
        }

        AnsiConsole.MarkupLine($"[bold green]Success[/] {Success}");
        AnsiConsole.MarkupLine($"[bold red]Failed[/] {Failed}");

        // non-zero when anything failed, so scripts and CI can tell
        return Failed == 0 ? 0 : 1;
    }

    /// <summary>Records a failed file: one line normally, the whole exception with <c>--debug</c>.</summary>
    protected void ReportFailure(string input, Exception e)
    {
        if (Verbose)
        {
            Log.Error(e, "Failed: {input:l}", input);
        }
        else
        {
            Log.Error("Failed: {input:l}: {message:l}", input, e.Message);
        }

        Interlocked.Increment(ref Failed);
    }

    protected virtual void ProcessFiles(string input, string? output)
    {
        if (File.Exists(input))
        {
            // get the new extension
            string newExt = Path.GetExtension(input).Equals(".xnb", StringComparison.OrdinalIgnoreCase) ? ".json" : ".xnb";

            // output is undefined or is a directory
            if (string.IsNullOrEmpty(output))
            {
                output = Path.ChangeExtension(input, newExt);
            }
            // output is a directory
            else if (Directory.Exists(output))
            {
                output = Path.Combine(output, Path.ChangeExtension(Path.GetFileName(input), newExt));
            }

            // call the function
            ProcessFile(input, output);
        }
        else
        {
            // fall back to writing alongside the input when no output was given
            string baseOutput = string.IsNullOrEmpty(output) ? input : output;

            // each file is processed through its own XnbStream/ContentReader instance, so
            // it's safe to fan the whole directory out across threads
            Parallel.ForEach(
                Directory.EnumerateFiles(input, "*.*", SearchOption.AllDirectories).Where(file => SupportedExtensions.Contains(Path.GetExtension(file))),
                file =>
                {
                    // mirror the input's relative directory structure under the base output directory
                    string relativeDir = Path.GetRelativePath(input, Path.GetDirectoryName(file)!);
                    string newFolder = relativeDir == "." ? baseOutput : Path.Combine(baseOutput, relativeDir);
                    Directory.CreateDirectory(newFolder);
                    ProcessFiles(file, newFolder);
                });
        }
    }

    protected abstract void ProcessFile(string input, string output);
}
