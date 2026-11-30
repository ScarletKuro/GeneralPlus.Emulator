// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            DesktopOptions options = DesktopOptions.Parse(arguments);
            using var window = new EmulatorWindow(options);
            Application.Run(window);
            return window.ExitCode;
        }
        catch (Exception exception)
        {
            MessageBox.Show(exception.Message, "Managed emulator", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
