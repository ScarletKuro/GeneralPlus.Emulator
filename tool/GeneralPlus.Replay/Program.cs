// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Replay;

internal static class Program
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int Mismatch = 2;
    private const int OverBudget = 3;
    private const int Unsupported = 4;
    // The host compiles and tiers up the emulator in its first emulated
    // seconds; --max-host-ms judges the steady state after them.
    private const int WarmUpSeconds = 2;

    private static int Main(string[] arguments)
    {
        if (arguments.Length == 0 || arguments.Contains("--help"))
        {
            Console.WriteLine("Usage: GeneralPlus.Replay --rom ROM [--boot BIOS] [--save SAVE] [--profile ID] [--profiles DIR]");
            Console.WriteLine("         [--script SCRIPT | --scenario NAME | --seconds N] [--output DIR] [--trace FILE]");
            Console.WriteLine("         [--watch HEX,HEX...] [--repeat N] [--diagnostics] [--expect BASELINE_DIR_OR_GZIP]");
            Console.WriteLine("         [--expect-trace TRACE] [--max-host-ms N] [--export-save NEW_SAVE] [--step-check]");
            Console.WriteLine("         [--audio NEW_WAV]");
            Console.WriteLine("Plays SCRIPT (a JSON scenario, or lines of \"FRAMES INPUTS\" such as \"30 right\" or \"4 up,A\")");
            Console.WriteLine("from SAVE or from boot; without a script, presses the first two buttons periodically for N");
            Console.WriteLine("seconds (default 20). Omit --boot for independent mode. DIR receives a screenshot per step,");
            Console.WriteLine("frames.csv, report.json and trace.txt. --trace writes one fingerprint line per emulated second.");
            Console.WriteLine("Exit 2: an assertion, baseline or trace differs; 3: an emulated second after the first two took");
            Console.WriteLine("longer than --max-host-ms; 4: the game cannot run in the requested mode. --step-check compares every");
            Console.WriteLine("frame with a second machine executing instruction by instruction (exit 2 on a difference).");
            return arguments.Length == 0 ? Failure : Success;
        }
        ReplayOptions? options = null;
        try
        {
            options = ReplayOptions.Parse(arguments);
            ReplayResult result = new ReplayRunner(options).Run();
            ReplayReport.WriteTrace(options, result.Seconds);
            if (options.ExpectTrace is string baseline)
            {
                ReplayReport.CompareTrace(baseline, result.Seconds);
            }
            if (options.ExportSave is string export && result.Save is byte[] save)
            {
                using var file = new FileStream(export, FileMode.CreateNew, FileAccess.Write);
                file.Write(save);
            }
            string start = result.Resumed ? "resumed the save" : options.Save is null ? "booted" : "booted with the save's flash";
            string where = options.Output is null ? "" : $"; output in {Path.GetFullPath(options.Output)}";
            Console.WriteLine($"{result.Device}: {start}, {result.Scenario}{where}.");
            ReplayReport.Write(options, result, Console.Out);
            int warmUp = result.Seconds.Length > WarmUpSeconds ? WarmUpSeconds : 0;
            long worst = result.Seconds.Skip(warmUp).Max(second => second.HostMilliseconds);
            if (options.MaxHostMilliseconds is int budget && worst > budget)
            {
                string message = $"Slower than the {budget} ms budget: worst emulated second after warm-up took {worst} ms.";
                Console.Error.WriteLine(message);
                ReplayReport.WriteFailure(options, message, OverBudget);
                return OverBudget;
            }
            return Success;
        }
        catch (VerificationException exception)
        {
            Console.Error.WriteLine($"Verification failed: {exception.Message}");
            ReplayReport.WriteFailure(options, exception.Message, Mismatch);
            return Mismatch;
        }
        catch (NotSupportedException exception)
        {
            Console.Error.WriteLine($"Unsupported: {exception.Message}");
            ReplayReport.WriteFailure(options, exception.Message, Unsupported);
            return Unsupported;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or InvalidDataException or FormatException or OverflowException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Replay failed: {exception.Message}");
            ReplayReport.WriteFailure(options, exception.Message, Failure);
            return Failure;
        }
    }
}
