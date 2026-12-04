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
            if (arguments.Length == 1 && arguments[0] == "--recording-tests")
            {
                RecordingTests.Run();
                return 0;
            }
            if (arguments.Length == 1 && arguments[0] == "--input-configuration-tests")
            {
                InputConfigurationTests.Run();
                return 0;
            }
            if (arguments.Length == 1 && arguments[0] == "--startup-tests")
            {
                StartupTests.Run();
                return 0;
            }
            if (arguments.Length == 1 && arguments[0] == "--audio-stream-tests")
            {
                AudioStreamTests.Run();
                return 0;
            }
            if (arguments.Length == 1 && arguments[0] == "--emulation-loop-tests")
            {
                EmulationLoopTests.Run();
                return 0;
            }
            DesktopMenuTests.Run(arguments[0]);
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
