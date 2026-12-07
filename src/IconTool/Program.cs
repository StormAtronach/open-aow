using Aow.AppIcon;
using Aow.Rtl.Host;

namespace Aow.IconTool;

internal static class Program
{
    public static int Main(string[] arguments)
    {
        ProcessSafety.Initialize();
        try
        {
            if (arguments.Length == 0)
            {
                Usage();
                return 1;
            }

            switch (arguments[0])
            {
                case "generate":
                    IconSet.Write(
                        webpPath: Require(arguments, name: "--webp"),
                        outputDirectory: Require(arguments, name: "--out"));
                    return 0;
                case "integrate":
                    PublishedLaunchers.Integrate(
                        publishDirectory: Require(arguments, name: "--publish"),
                        runtimeIdentifier: Require(arguments, name: "--rid"),
                        iconDirectory: Require(arguments, name: "--icons"),
                        version: Require(arguments, name: "--version"));
                    return 0;
                default:
                    Usage();
                    return 1;
            }
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void Usage()
    {
        Console.Error.WriteLine("Aow.IconTool generate --webp PATH --out DIRECTORY");
        Console.Error.WriteLine("Aow.IconTool integrate --publish DIRECTORY --rid RID --icons DIRECTORY --version TEXT");
    }

    private static string Require(string[] arguments, string name)
    {
        for (int i = 0; i < arguments.Length - 1; i++)
        {
            if (arguments[i] == name)
            {
                return arguments[i + 1];
            }
        }

        throw new ArgumentException($"Missing {name}.");
    }
}
