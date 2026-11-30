// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;

namespace GeneralPlus.Desktop.Tests;

internal static class StartupTests
{
    public static void Run()
    {
        Assembly desktop = Assembly.Load("GeneralPlus.Desktop");
        Type type = desktop.GetType("GeneralPlus.Desktop.DesktopOptions", true)!;
        object options = type.GetMethod("Parse")!.Invoke(null, [Array.Empty<string>()])!;
        if ((string)type.GetProperty("GamePath")!.GetValue(options)! != ""
            || (string)type.GetProperty("BootPath")!.GetValue(options)! != ""
            || type.GetProperty("BootMode")!.GetValue(options)!.ToString() != "Independent")
        {
            throw new Exception("Startup must not assume a bundled game or boot image.");
        }
        using var window = (Form)Activator.CreateInstance(desktop.GetType("GeneralPlus.Desktop.EmulatorWindow", true)!, options)!;
        window.Show();
        Application.DoEvents();
        if (!window.Text.Contains("No ROM loaded"))
        {
            throw new Exception("An empty checkout must open the ROM-selection frontend.");
        }
        window.Close();
        Console.WriteLine("PASS: empty-checkout startup without a game or vendor boot image.");
    }
}
