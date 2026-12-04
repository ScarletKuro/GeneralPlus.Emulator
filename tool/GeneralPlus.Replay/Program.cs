// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Replay;

internal static class Program
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int Unsupported = 4;

    private static int Main(string[] arguments)
    {
        if (arguments.Length == 0 || arguments.Contains("--help"))
        {
            Console.WriteLine("Usage: GeneralPlus.Replay --rom ROM --script SCRIPT --output DIR [--save SAVE] [--boot BIOS]");
            Console.WriteLine("                          [--profile ID] [--watch HEX,HEX...] [--repeat N]");
            Console.WriteLine("Plays SCRIPT (lines of \"FRAMES INPUTS\", e.g. \"30 right\" or \"4 up,A\") from SAVE, or from");
            Console.WriteLine("boot. Writes a screenshot per step and frames.csv to DIR. --watch records RAM words after");
            Console.WriteLine("every frame; --repeat N reports each frame's fastest time over N runs.");
            return arguments.Length == 0 ? Failure : Success;
        }
        try
        {
            ReplayOptions options = ReplayOptions.Parse(arguments);
            IReadOnlyList<InputStep> steps = InputScript.Read(options.Script);
            var runner = new ReplayRunner(options, steps);
            IReadOnlyList<FrameRecord> frames = runner.Run();
            string start = options.Save is null ? "booted" : runner.Resumed ? "resumed the save" : "booted with the save's flash";
            Console.WriteLine($"{runner.Controls!.Name}: {start}; output in {Path.GetFullPath(options.Output)}.");
            ReplayReport.Write(options, steps, frames, Console.Out);
            if (!runner.Deterministic)
            {
                Console.Error.WriteLine("Warning: runs executed different instruction counts; emulation was not deterministic.");
            }
            return Success;
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine("Unsupported: " + exception.Message);
            return Unsupported;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or FormatException or NotSupportedException)
        {
            Console.Error.WriteLine("Replay failed: " + exception.Message);
            return Failure;
        }
    }
}
