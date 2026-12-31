using CompatLab.Core;

namespace CompatLab.Cli;

public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            return CliApp.Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"{AppInfo.ProductName} failed unexpectedly: {ex.Message}");
            return 1;
        }
    }
}
