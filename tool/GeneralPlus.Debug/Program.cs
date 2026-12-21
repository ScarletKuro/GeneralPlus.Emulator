// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Debug;

internal static class Program
{
    private static int Main(string[] arguments)
    {
        if (arguments.Length == 0 || arguments.Contains("--help"))
        {
            Console.WriteLine("GeneralPlus.Debug --rom ROM [--boot BIOS] [--save SAVE] [--profile ID] [--labels FILE] [--commands FILE]");
            Console.WriteLine("GeneralPlus.Debug --nand ROM [--eeprom FILE] [--steps COUNT] [--until HEX_PC] [--png FILE]");
            Console.WriteLine("Persistent guest debugger: one text command per line from stdin or FILE; '#' starts a comment.");
            Console.WriteLine("Each command echoes as '> command', then its result; failures print 'error: ...' and the exit code is 1.");
            Console.WriteLine(DebugProtocol.Help);
            return arguments.Length == 0 ? 1 : 0;
        }
        try
        {
            if (arguments.Contains("--nand"))
            {
                return NandBoot.Run(arguments);
            }
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int index = 0; index < arguments.Length; index += 2)
            {
                if (arguments[index] is not ("--rom" or "--boot" or "--save" or "--profile" or "--profiles" or "--labels" or "--commands") || index + 1 == arguments.Length)
                {
                    throw new ArgumentException($"Unknown option or missing value: {arguments[index]}");
                }
                options.Add(arguments[index], arguments[index + 1]);
            }
            var loaded = new DiagnosticSession(options.GetValueOrDefault("--rom") ?? throw new ArgumentException("--rom is required."),
                options.GetValueOrDefault("--boot"), options.GetValueOrDefault("--save"), options.GetValueOrDefault("--profile", "auto"),
                options.GetValueOrDefault("--profiles"));
            var protocol = new DebugProtocol(loaded.Session, loaded.Controls, DebugLabels.Load(options.GetValueOrDefault("--labels")));
            using TextReader input = options.TryGetValue("--commands", out string? path) ? File.OpenText(path) : Console.In;
            bool failed = false;
            while (input.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
                {
                    continue;
                }
                Console.WriteLine($"> {line.Trim()}");
                try
                {
                    DebugRequest request = DebugProtocol.Parse(line);
                    Console.WriteLine(protocol.Execute(request));
                    if (request.Command == "quit")
                    {
                        break;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or IOException or FormatException or InvalidOperationException
                    or InvalidDataException or NotSupportedException or OverflowException)
                {
                    failed = true;
                    Console.WriteLine($"error: {exception.Message}");
                }
            }
            return failed ? 1 : 0;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or FormatException or NotSupportedException
            or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"error: {exception.Message}");
            return 1;
        }
    }
}
