// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using BootMode = GeneralPlus.Core.Chips.Gpl951.BootMode;

namespace GeneralPlus.Desktop.Tests;

internal static partial class InputConfigurationTests
{
    private static string CreateLcdSelection(string directory, string profiles, byte[] image)
    {
        image[^1] = 1;
        string game = Path.Combine(directory, "lcd.rom");
        File.WriteAllBytes(game, image);
        string hash = Convert.ToHexString(SHA1.HashData(image));
        File.WriteAllText(Path.Combine(profiles, "lcd.json"), $$"""
            {
              "id": "lcd", "name": "LCD board", "romSha1": ["{{hash}}"],
              "display": { "width": 320, "height": 240, "externalLcd": true },
              "buttons": { "B": [{ "port": "C", "bit": 1, "activeLow": false }] }
            }
            """);
        return game;
    }

    private static string CreateNandSelection(string directory, string profiles)
    {
        string game = Path.Combine(directory, "nand.rom");
        using var stream = File.Create(game);
        stream.SetLength(CartridgeFile.RawNandSize);
        Span<byte> header = stackalloc byte[66];
        header.Clear();
        "PGandnandn"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..], 0x400);
        BinaryPrimitives.WriteUInt16LittleEndian(header[24..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[64..], 0xee41);
        stream.Write(header);
        stream.Position = 0;
        string hash = Convert.ToHexString(SHA1.HashData(stream));
        File.WriteAllText(Path.Combine(profiles, "nand.json"), $$"""
            {
              "id": "nand", "name": "NAND board", "isDefault": true, "romSha1": ["{{hash}}"],
              "cartridge": "nand",
              "eeprom": { "clock": 3, "data": 4 },
              "buttons": { "A": [{ "port": "A", "bit": 12, "activeLow": true }] }
            }
            """);
        return game;
    }

    private static void CheckRomSelection(Form window, ToolStripMenuItem controls, string lcdGame, string nandGame,
        string firstGame, string directory)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        Type type = window.GetType();
        Call("SelectControls", "custom");
        object selection = Call("CreateSelection", lcdGame, BootMode.Independent, "");
        Expect((string)selection.GetType().GetProperty("Controls")!.GetValue(selection)! == "auto",
            "Opening a different ROM discards an explicit profile belonging to the previous device.");
        Call("ApplySelection", selection);
        Call("SetPaused", true);
        Gpl951xx machine = Machine();
        machine.RunFrame();
        Expect(machine.UsesExternalLcd && machine.Pixels[0] == 0xffff0000,
            "ROM detection connects the LCD before firmware sends its startup commands.");

        Call("SelectControls", "custom");
        Expect(!machine.UsesExternalLcd && machine.Frames == 0,
            "Changing display hardware restarts firmware initialization.");
        machine.RunFrame();
        Call("SelectControls", "auto");
        Expect(machine.UsesExternalLcd && machine.Frames == 0,
            "Returning to Automatic restarts the matching board without a manual cold boot.");
        machine.RunFrame();
        Expect(machine.Pixels[0] == 0xffff0000, "The reconnected LCD receives fresh startup commands.");

        // Reproduce an old save made while the same ROM had a wrong board selected.
        string save = Path.Combine(directory, "wrong-board.sav");
        SpiSession wrong = SpiSession.LoadIndependent(lcdGame, save);
        wrong.Machine.RunFrame();
        wrong.SaveSession(0);
        object savedSelection = selection.GetType().GetMethod("WithSelection")!
            .Invoke(selection, [lcdGame, BootMode.Independent, "", save])!;
        Call("ApplySelection", Call("CreateSelection", firstGame, BootMode.Independent, ""));
        Call("ApplySelection", savedSelection);
        Call("SetPaused", true);
        machine = Machine();
        Expect(machine.UsesExternalLcd && machine.Frames == 0,
            "A checkpoint with incompatible display hardware falls back to firmware startup.");
        machine.RunFrame();
        Expect(machine.Pixels[0] == 0xffff0000, "A bad old checkpoint cannot leave the new LCD black.");

        Call("SelectControls", "custom");
        object sameRom = Call("CreateSelection", lcdGame, BootMode.ReferenceRom, "boot.rom");
        Expect((string)sameRom.GetType().GetProperty("Controls")!.GetValue(sameRom)! == "custom",
            "Changing boot mode for the same ROM retains its selected profile.");

        string?[] Available() => controls.DropDownItems.OfType<ToolStripMenuItem>()
            .Where(item => item.Available).Select(item => item.Text).ToArray();

        string?[] original = Available();
        Expect(original.Contains("Custom board") && !original.Contains("NAND board"),
            "The SPI controls menu hides profiles for other chips.");
        Call("ApplySelection", Call("CreateSelection", nandGame, BootMode.Independent, ""));
        Expect(Available().SequenceEqual(["Automatic", "NAND board"]),
            "Opening NAND leaves only Automatic and the matching board.");
        Call("ApplySelection", Call("CreateSelection", firstGame, BootMode.Independent, ""));
        Expect(Available().SequenceEqual(original), "Returning to SPI restores its profiles.");

        object Call(string method, params object[] arguments)
        {
            return type.GetMethod(method, flags)!.Invoke(window, arguments)!;
        }

        Gpl951xx Machine()
        {
            return ((DeviceSession)type.GetField("_session", flags)!.GetValue(window)!).SpiSession.Machine;
        }
    }
}
