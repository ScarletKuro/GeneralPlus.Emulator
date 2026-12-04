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
            Console.WriteLine("GeneralPlus.Debug --rom ROM [--boot BIOS] [--save SAVE] [--profile ID] [--commands FILE]");
            Console.WriteLine("Persistent guest debugger. Read text commands or JSON objects, one per line, from stdin.");
            Console.WriteLine("Every response is versioned JSONL. Try help, state, disasm, step 1, run 10000, quit.");
            return arguments.Length == 0 ? 1 : 0;
        }
        try
        {
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int index = 0; index < arguments.Length; index += 2)
            {
                if (arguments[index] is not ("--rom" or "--boot" or "--save" or "--profile" or "--profiles" or "--commands") || index + 1 == arguments.Length)
                {
                    throw new ArgumentException("Unknown option or missing value: " + arguments[index]);
                }
                options.Add(arguments[index], arguments[index + 1]);
            }
            var loaded = new DiagnosticSession(options.GetValueOrDefault("--rom") ?? throw new ArgumentException("--rom is required."),
                options.GetValueOrDefault("--boot"), options.GetValueOrDefault("--save"), options.GetValueOrDefault("--profile", "auto"),
                options.GetValueOrDefault("--profiles"));
            var protocol = new DebugProtocol(loaded.Session, loaded.Controls);
            using TextReader input = options.TryGetValue("--commands", out string? path) ? File.OpenText(path) : Console.In;
            bool failed = false;
            while (input.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
                {
                    continue;
                }
                DebugRequest? request = null;
                try
                {
                    request = DebugProtocol.Parse(line);
                    object result = protocol.Execute(request);
                    Console.WriteLine(DiagnosticJson.Serialize(new { Version = 1, request.Id, Ok = true, Result = result }));
                    if (request.Command == "quit")
                    {
                        break;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or IOException or FormatException or InvalidOperationException
                    or NotSupportedException or OverflowException or JsonException)
                {
                    failed = true;
                    Console.WriteLine(DiagnosticJson.Serialize(new { Version = 1, Id = request?.Id, Ok = false, Error = exception.Message }));
                }
            }
            return failed ? 1 : 0;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or FormatException or NotSupportedException
            or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine(DiagnosticJson.Serialize(new { Version = 1, Ok = false, Error = exception.Message }));
            return 1;
        }
    }
}
