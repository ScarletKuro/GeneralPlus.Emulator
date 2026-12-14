// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeneralPlus.Desktop.Tests;

internal static partial class DesktopMenuTests
{
    public static void Run(string destination)
    {
        destination = Path.GetFullPath(destination);
        string images = Path.Combine(destination, "Images with spaces");
        Directory.CreateDirectory(images);
        string game = Path.Combine(images, "menu-game.rom");
        string bios = Path.Combine(images, "synthetic-bios.bin");
        string invalid = Path.Combine(images, "invalid.rom");
        var bytes = new byte[8388608];
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x80), 0xee41);
        File.WriteAllBytes(game, bytes);
        bytes = new byte[8192];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, 0xee41);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8190), 0x8000);
        File.WriteAllBytes(bios, bytes);
        File.WriteAllBytes(invalid, [1]);

        string report = Path.Combine(destination, "selected.json");
        Assembly desktop = Assembly.Load("GeneralPlus.Desktop");
        Type optionsType = desktop.GetType("GeneralPlus.Desktop.DesktopOptions", throwOnError: true)!;
        string[] arguments =
        [
            "--rom", Path.Combine(destination, "missing.rom"),
            "--boot", Path.Combine(destination, "missing-bios.bin"),
            "--save", Path.Combine(destination, "initial.sav"),
            "--offline-time", "keep",
            "--report", report,
            "--capture", Path.Combine(destination, "menu.png")
        ];
        object options = optionsType.GetMethod("Parse")!.Invoke(null, [arguments])!;
        using var window = (Form)Activator.CreateInstance(desktop.GetType("GeneralPlus.Desktop.EmulatorWindow", true)!, options)!;
        window.Show();
        Pump();
        Expect(window.Text.Contains("No ROM loaded"), "Missing defaults leave the menu window available.");
        Menu(window, "Boot mode", "Independent (no BIOS)").PerformClick();
        Expect(window.Text.Contains("Independent BIOS"), "Boot mode can be selected before opening a ROM.");

        Task picker = DesktopDialogDriver.CompleteFileDialog("Open game ROM", game);
        Menu(window, "File", "Open ROM…").PerformClick();
        picker.GetAwaiter().GetResult();
        Expect(window.Text.Contains("menu-game.rom"),
            $"The ROM picker loads a file from a path containing spaces. Actual title: {window.Text}");
        Pump();
        ButtonNamed(window, "Pause").PerformClick();
        int independentFrame = Frame(window);
        Expect(independentFrame > 0, "The selected game executes.");
        CheckControls(window);
        Menu(window, "File", "Save game").PerformClick();
        string independentSave = Directory.GetFiles(destination, "*.independent.*.sav").Single();

        picker = DesktopDialogDriver.CompleteFileDialog("Open game ROM", null);
        Menu(window, "File", "Open ROM…").PerformClick();
        picker.GetAwaiter().GetResult();
        Expect(Frame(window) == independentFrame, "Cancelling the picker preserves the active session and pause state.");

        picker = DesktopDialogDriver.CompleteFileDialog("Choose reference BIOS", bios);
        Menu(window, "Boot mode", "Reference BIOS").PerformClick();
        picker.GetAwaiter().GetResult();
        Expect(Menu(window, "Boot mode", "Reference BIOS").Checked, "Reference mode is checked after BIOS selection.");
        ButtonNamed(window, "Resume").PerformClick();
        Pump();
        ButtonNamed(window, "Pause").PerformClick();
        int referenceFrame = Frame(window);
        Expect(referenceFrame > 0, "The reference BIOS selection executes.");
        Menu(window, "Boot mode", "Independent (no BIOS)").PerformClick();
        Expect(Menu(window, "Boot mode", "Independent (no BIOS)").Checked
            && !Menu(window, "Boot mode", "Reference BIOS").Checked, "The menu reflects the active boot mode.");
        Expect(Frame(window) == independentFrame, "Returning to a selection restores its own saved progress.");
        string referenceSave = Directory.GetFiles(destination, "*.rom.*.sav").Single();
        Expect(referenceSave != independentSave, "Boot modes have separate save paths.");

        picker = DesktopDialogDriver.CompleteFileDialog("Open game ROM", invalid);
        Task error = DesktopDialogDriver.DismissMessage("Cannot open selection");
        Menu(window, "File", "Open ROM…").PerformClick();
        Task.WhenAll(picker, error).GetAwaiter().GetResult();
        Expect(Frame(window) == independentFrame && window.Text.Contains("menu-game.rom"),
            "A rejected ROM preserves the active game.");

        string reopenedReport = Path.Combine(destination, "reopened.json");
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string argument in new[]
        {
            "exec", "--runtimeconfig", Path.Combine(AppContext.BaseDirectory, "GeneralPlus.Desktop.Tests.runtimeconfig.json"),
            "--depsfile", Path.Combine(AppContext.BaseDirectory, "GeneralPlus.Desktop.Tests.deps.json"),
            Path.Combine(AppContext.BaseDirectory, "GeneralPlus.Desktop.dll"),
            "--rom", game, "--boot", bios, "--bios", "rom", "--save", referenceSave,
            "--offline-time", "keep", "--frames", "1", "--report", reopenedReport
        })
        {
            start.ArgumentList.Add(argument);
        }
        using (Process other = Process.Start(start)!)
        {
            if (!other.WaitForExit(10000))
            {
                other.Kill();
                other.WaitForExit();
                throw new Exception("The previous selection's save lock was not released.");
            }
            Expect(other.ExitCode == 0, "Another process can open the previous selection's save.");
        }
        using (JsonDocument reopened = JsonDocument.Parse(File.ReadAllText(reopenedReport)))
        {
            Expect(reopened.RootElement.GetProperty("Restored").GetBoolean()
                && reopened.RootElement.GetProperty("InitialFrame").GetInt32() == referenceFrame,
                "Switching away saves progress before releasing the previous lock.");
        }
        window.Close();
        using JsonDocument selected = JsonDocument.Parse(File.ReadAllText(report));
        Expect(selected.RootElement.GetProperty("BootMode").GetString() == "Independent"
            && selected.RootElement.GetProperty("GamePath").GetString() == game
            && selected.RootElement.GetProperty("Saved").GetBoolean(), "Closing saves the selected ROM and mode.");
        Console.WriteLine("PASS: empty startup, ROM/BIOS pickers, cancellation, boot-mode checks, per-selection save/restore, "
            + "invalid-ROM recovery, cross-process save-lock transfer, keyboard/mouse finger controls and cold boot.");
        Console.WriteLine($"Disposable menu reports and screenshot: {destination}");
    }

    private static ToolStripMenuItem Menu(Form window, string root, string name)
    {
        var parent = window.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == root);
        return parent.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == name);
    }

    private static Button ButtonNamed(Control control, string name)
    {
        return Children(control).OfType<Button>().Single(button => button.Text == name);
    }

    private static IEnumerable<Control> Children(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control nested in Children(child))
            {
                yield return nested;
            }
        }
    }

    private static int Frame(Form window)
    {
        string text = Children(window).OfType<Label>().Select(label => label.Text)
            .Single(text => Regex.IsMatch(text, "Frame [0-9,]+"));
        return int.Parse(Regex.Match(text, "Frame ([0-9,]+)").Groups[1].Value.Replace(",", ""));
    }

    private static void Pump()
    {
        var time = Stopwatch.StartNew();
        while (time.Elapsed < TimeSpan.FromMilliseconds(250))
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
