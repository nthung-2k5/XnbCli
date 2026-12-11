// See https://aka.ms/new-console-template for more information

using Spectre.Console.Cli;
using XnbCli;

var app = new CommandApp();
app.Configure(config =>
{
    config.SetApplicationName("xnbcli");

    config.AddCommand<UnpackCommand>("unpack").WithDescription("Used to unpack XNB files");
    config.AddCommand<PackCommand>("pack").WithDescription("Used to pack XNB files (not supported yet)").IsHidden();
    config.AddCommand<ListCommand>("list").WithDescription("Unpack XNB file and read the first reader only");
});

return app.Run(args);
