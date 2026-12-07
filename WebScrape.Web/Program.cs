using WebScrape;

// No arguments (or `serve`) starts the web UI; anything else is a command. See CommandLine.Usage
// (WebScrape.Core/CommandLine.cs).

var command = CommandLine.Parse(args);
if (command is UsageError usage)
{
    Console.WriteLine(usage.Message);
    Console.WriteLine();
    Console.WriteLine(CommandLine.Usage);
    return 1;
}

if (command is ServeCommand serve)
{
    await WebUi.RunAsync(serve.HostArgs.ToArray());
    return 0;
}

return await Cli.RunAsync(command);
