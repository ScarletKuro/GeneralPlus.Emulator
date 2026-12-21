// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Disassembly;

namespace GeneralPlus.Debug;

internal static class NandBoot
{
    internal static int Run(string[] arguments)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < arguments.Length; i += 2)
        {
            if (arguments[i] is not ("--nand" or "--eeprom" or "--steps" or "--until" or "--png") || i + 1 == arguments.Length)
            {
                throw new ArgumentException($"Unknown option or missing value: {arguments[i]}");
            }
            options.Add(arguments[i], arguments[i + 1]);
        }
        if (!int.TryParse(options.GetValueOrDefault("--steps", "1000000"), out int limit) || limit < 1)
        {
            throw new ArgumentException("--steps requires a positive instruction count.");
        }
        uint until = uint.MaxValue;
        if (options.TryGetValue("--until", out string? target)
            && (!uint.TryParse(target, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out until) || until > 0x3fffff))
        {
            throw new ArgumentException("--until requires a 22-bit hexadecimal word address.");
        }
        var chip = new Gpl16238B(File.ReadAllBytes(options["--nand"]));
        byte[] initial = options.TryGetValue("--eeprom", out string? path) ? File.ReadAllBytes(path) : Erased();
        var eeprom = new Ft24c08a(initial);
        chip.Buttons[0] = 0xff00;
        chip.Buttons[2] = 0x0420;
        chip.PortD = new EepromProfile { Clock = 3, Data = 4 }.Connect(eeprom);

        var cpu = chip.Cpu;
        int steps = 0;
        long cycles = 0;
        void Report()
        {
            uint pc = cpu.ProgramCounter;
            Console.WriteLine($"steps={steps} cycles={cycles} pc={pc:x6} sp={cpu.State.Registers[0]:x4} "
                + $"frames={chip.VerticalBlanks} dma={chip.DmaTransfers} nand={chip.NandReads} eeprom={eeprom.Reads}/{eeprom.Writes} io={chip.LastRegisterRead:x4}");
        }
        Report();
        while (steps < limit && cpu.ProgramCounter != until)
        {
            cycles += chip.Step();
            steps++;
            if (steps % 1000000 == 0)
            {
                Report();
            }
        }
        if (steps % 1000000 != 0)
        {
            Report();
        }
        Console.WriteLine(UnspDisassembler.Decode(cpu.ProgramCounter, chip.Read).Text);
        if (chip.UnmodelledFeatures.Count != 0)
        {
            Console.WriteLine($"Not modelled: {string.Join(", ", chip.UnmodelledFeatures)}");
        }
        if (options.TryGetValue("--png", out string? output))
        {
            const int width = 320;
            const int height = 240;
            var pixels = new uint[width * height];
            chip.Render(pixels, width, height);
            PngWriter.Write(output, pixels, width, height);
        }
        return until == uint.MaxValue || cpu.ProgramCounter == until ? 0 : 1;
    }

    private static byte[] Erased()
    {
        var image = new byte[1024];
        Array.Fill(image, (byte)0xff);
        return image;
    }
}
