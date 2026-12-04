// SPDX-License-Identifier: GPL-2.0-or-later

using System.Text.Json;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.GameTrace;

internal static class Program
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int TraceMismatch = 2;
    private const int OverBudget = 3;
    private const int Unsupported = 4;

    private static int Main(string[] arguments)
    {
        if (arguments.Length == 0 || arguments.Contains("--help"))
        {
            Console.WriteLine("Usage: GeneralPlus.GameTrace --rom ROM [--boot BIOS] [--seconds N] [--output TRACE]");
            Console.WriteLine("                             [--expect TRACE] [--max-host-ms N]");
            Console.WriteLine("                             [--script SCENARIO] [--save SAVE] [--profile ID]");
            Console.WriteLine("                             [--diagnostics DIR] [--expect-frames BASELINE_GZIP]");
            Console.WriteLine("Omit --boot for independent mode. --expect compares fingerprints with an earlier");
            Console.WriteLine("trace (exit 2 on mismatch); --max-host-ms fails (exit 3) when any emulated second");
            Console.WriteLine("takes longer on the host. Exit 4: the game cannot run in the requested mode.");
            return arguments.Length == 0 ? Failure : Success;
        }
        try
        {
            TraceOptions options = TraceOptions.Parse(arguments);
            string[]? expected = options.Expect is null ? null : File.ReadAllLines(options.Expect);
            using TextWriter output = options.Output is null ? Console.Out : new StreamWriter(options.Output);
            long total = 0;
            long worst = 0;
            int seconds = 0;
            foreach (TraceSecond second in TraceRecorder.Record(options))
            {
                output.WriteLine(second);
                output.Flush();
                total += second.HostMilliseconds;
                worst = Math.Max(worst, second.HostMilliseconds);
                seconds++;
                if (expected is not null && (second.Second >= expected.Length
                    || TraceSecond.FingerprintOf(expected[second.Second]) != second.Fingerprint))
                {
                    Console.Error.WriteLine($"Trace mismatch at emulated second {second.Second}.");
                    return TraceMismatch;
                }
            }
            if (expected is not null && seconds != expected.Length)
            {
                Console.Error.WriteLine("Trace lengths differ; the run ended before the baseline.");
                return TraceMismatch;
            }
            Console.Error.WriteLine($"Host time per emulated second: average {total / seconds} ms, worst {worst} ms.");
            if (options.MaxHostMilliseconds is { } budget && worst > budget)
            {
                Console.Error.WriteLine($"Slower than the {budget} ms budget.");
                return OverBudget;
            }
            return Success;
        }
        catch (VerificationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return TraceMismatch;
        }
        catch (NotSupportedException exception)
        {
            Console.Error.WriteLine("Unsupported: " + exception.Message);
            return Unsupported;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or FormatException or OverflowException or JsonException)
        {
            Console.Error.WriteLine("Trace failed: " + exception.Message);
            return Failure;
        }
    }
}
