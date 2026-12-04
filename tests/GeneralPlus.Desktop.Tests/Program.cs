// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop.Tests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            switch (arguments)
            {
                case ["--recording-tests"]:
                    RecordingTests.Run();
                    return 0;
                case ["--input-configuration-tests"]:
                    InputConfigurationTests.Run();
                    return 0;
                case ["--startup-tests"]:
                    StartupTests.Run();
                    return 0;
                case ["--audio-stream-tests"]:
                    AudioStreamTests.Run();
                    return 0;
                case ["--emulation-loop-tests"]:
                    EmulationLoopTests.Run();
                    return 0;
                default:
                    DesktopMenuTests.Run(arguments[0]);
                    return 0;
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
