using Asher.Patching.ContentPatcher.V2;
using System.Security.Cryptography;

namespace Asher.ContentPatcher.EffectPackager;

internal static class Program
{
    private const int ExitOk = 0;
    private const int ExitUsage = 1;
    private const int ExitInvalidInput = 2;
    private const int ExitOutputExists = 3;
    private const int ExitIoError = 4;

    private static int Main(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintUsage();
            return args.Length == 0 ? ExitUsage : ExitOk;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "pack":
                return args.Length == 3 ? Pack(args[1], args[2]) : UsageError("pack requires <input> <output>");
            case "inspect":
                return args.Length == 2 ? Inspect(args[1]) : UsageError("inspect requires <container>");
            default:
                return UsageError("unknown command '" + args[0] + "'");
        }
    }

    private static int Pack(string inputPath, string outputPath)
    {
        var inputFull = Path.GetFullPath(inputPath);
        var outputFull = Path.GetFullPath(outputPath);

        if (string.Equals(inputFull, outputFull, StringComparison.OrdinalIgnoreCase))
            return Fail(ExitInvalidInput, "output must differ from input; the input file is never modified");

        if (File.Exists(outputFull))
            return Fail(ExitOutputExists, "output already exists: " + outputFull);

        byte[] raw;
        try
        {
            raw = File.ReadAllBytes(inputFull);
        }
        catch (Exception ex)
        {
            return Fail(ExitIoError, "cannot read input: " + ex.Message);
        }

        if (!XnaEffectContainer.TryWrap(raw, out var container, out var error))
            return Fail(ExitInvalidInput, error);

        try
        {
            File.WriteAllBytes(outputFull, container);
        }
        catch (Exception ex)
        {
            return Fail(ExitIoError, "cannot write output: " + ex.Message);
        }

        Console.WriteLine("status=packed");
        Console.WriteLine("input=" + inputFull);
        Console.WriteLine("output=" + outputFull);
        Console.WriteLine("raw_bytes=" + raw.Length);
        Console.WriteLine("container_bytes=" + container.Length);
        Console.WriteLine("raw_sha256=" + Sha256(raw));
        Console.WriteLine("container_sha256=" + Sha256(container));
        return ExitOk;
    }

    private static int Inspect(string containerPath)
    {
        byte[] container;
        try
        {
            container = File.ReadAllBytes(Path.GetFullPath(containerPath));
        }
        catch (Exception ex)
        {
            return Fail(ExitIoError, "cannot read container: " + ex.Message);
        }

        if (!XnaEffectContainer.TryUnwrap(container, out var payload, out var error))
            return Fail(ExitInvalidInput, error);

        Console.WriteLine("status=valid");
        Console.WriteLine("container=" + Path.GetFullPath(containerPath));
        Console.WriteLine("magic=0x" + XnaEffectContainer.Magic.ToString("X8"));
        Console.WriteLine("header_bytes=" + XnaEffectContainer.HeaderSize);
        Console.WriteLine("payload_bytes=" + payload.Length);
        Console.WriteLine("payload_sha256=" + Sha256(payload));
        Console.WriteLine("container_bytes=" + container.Length);
        Console.WriteLine("container_sha256=" + Sha256(container));
        return ExitOk;
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private static int UsageError(string message)
    {
        Console.Error.WriteLine("error: " + message);
        PrintUsage();
        return ExitUsage;
    }

    private static int Fail(int code, string message)
    {
        Console.Error.WriteLine("error: " + message);
        return code;
    }

    private static bool IsHelp(string value)
    {
        return value == "-h" || value == "--help" || value == "/?";
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Asher ContentPatcher Effect packager");
        Console.WriteLine();
        Console.WriteLine("  pack <input-raw-fxo> <output-container>");
        Console.WriteLine("      Adds the 16-byte XNA Effect envelope. Never overwrites output.");
        Console.WriteLine();
        Console.WriteLine("  inspect <container>");
        Console.WriteLine("      Validates an XNA Effect container and prints payload facts.");
        Console.WriteLine();
        Console.WriteLine("Raw FXO is produced by: fxc.exe /nologo /T fx_2_0 /Fo effect.fxo effect.fx");
    }
}
