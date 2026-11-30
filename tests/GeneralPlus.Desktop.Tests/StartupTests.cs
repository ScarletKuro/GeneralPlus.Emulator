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
        string savePath = (string)type.GetProperty("SavePath")!.GetValue(options)!;
        if (Path.GetDirectoryName(savePath) != Path.Combine(AppContext.BaseDirectory, "Saves"))
        {
            throw new Exception("Default saves must live beside the emulator executable.");
        }
        object custom = type.GetMethod("Parse")!.Invoke(null, [new[] { "--save", "custom.sav" }])!;
        if ((string)type.GetProperty("SavePath")!.GetValue(custom)! != "custom.sav")
        {
            throw new Exception("An explicit save path must be preserved.");
        }
        object disabled = type.GetMethod("Parse")!.Invoke(null, [new[] { "--no-save" }])!;
        if (type.GetProperty("SavePath")!.GetValue(disabled) is not null)
        {
            throw new Exception("Saving must remain disabled with --no-save.");
        }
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
