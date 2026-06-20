using HtmlToUgui.Converter;

namespace HtmlToUgui.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args.Contains("-h") || args.Contains("--help"))
        {
            Console.WriteLine(Converter.Cli.Help);
            return 0;
        }
        if (args[0] != "convert")
        {
            Console.Error.WriteLine($"Unknown command \"{args[0]}\". Run with --help.");
            return 1;
        }
        try
        {
            var opts = Converter.Cli.Parse(args);
            return await Pipeline.ConvertAsync(opts, Console.WriteLine);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"\nError: {e.Message}");
            return 1;
        }
    }
}
