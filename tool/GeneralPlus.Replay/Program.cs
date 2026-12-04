// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Replay;

internal static class Program
{
    private const int Success = 0;
    private const int Failure = 1;

    private static int Main(string[] arguments)
    {
        if (arguments.Length == 0 || arguments.Contains("--help"))
        {
            Console.WriteLine("Usage: GeneralPlus.Replay --rom ROM --script SCRIPT --output DIR [--save SAVE] [--boot BIOS]");
            Console.WriteLine("                          [--profile ID] [--watch HEX,HEX...] [--repeat N]");
            Console.WriteLine("                          [--diagnostics] [--expect BASELINE_DIR_OR_GZIP] [--export-save NEW_SAVE]");
            Console.WriteLine("--scenario NAME selects a bundled scenario instead of --script. JSON scenarios support all device actions and assertions.");
            Console.WriteLine("Plays SCRIPT (lines of \"FRAMES INPUTS\", e.g. \"30 right\" or \"4 up,A\") from SAVE, or from");
            Console.WriteLine("boot. Writes a screenshot per step and frames.csv to DIR. --watch records RAM words after");
            Console.WriteLine("every frame; --repeat N reports each frame's fastest time over N runs.");
            return arguments.Length == 0 ? Failure : Success;
        }
        ReplayOptions? options = null;
        try
        {
            options = ReplayOptions.Parse(arguments);
            var runner = new ReplayRunner(options);
            IReadOnlyList<FrameRecord> frames = runner.Run();
            string start = runner.Resumed ? "resumed the save" : options.Save is null ? "booted" : "booted with the save's flash";
            Console.WriteLine($"{runner.Controls!.Name}: {start}; output in {Path.GetFullPath(options.Output)}.");
            ReplayReport.Write(options, frames, runner, Console.Out);
            return Success;
        }
        catch (VerificationException exception)
        {
            Console.Error.WriteLine("Verification failed: " + exception.Message);
            ReplayReport.WriteFailure(options, exception.Message, 2);
            return 2;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or FormatException or NotSupportedException or OverflowException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine("Replay failed: " + exception.Message);
            ReplayReport.WriteFailure(options, exception.Message, Failure);
            return Failure;
        }
    }
}
