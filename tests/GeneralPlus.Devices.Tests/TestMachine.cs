// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices.Tests;

internal static class TestMachine
{
    public static Gpl951xx Create(string profile = "chiikawa")
    {
        var machine = new Gpl951xx(new byte[8192], new byte[0x100000]);
        Controls(profile).ConfigureHardware(machine);
        machine.Bus.Memory[0] = 0x9241; // r1 = 1
        machine.Bus.Memory[1] = 0xd319; // [0x0200] = r1 (two words)
        machine.Bus.Memory[2] = 0x0200;
        machine.Bus.Memory[3] = 0xee44; // jump backwards to word 0
        machine.Cpu.SetProgramCounter(0);
        return machine;
    }

    /// <summary>A board of the profile whose ROM only loops.</summary>
    public static Gpl162xx CreateGpl162xx(HandheldControls controls)
    {
        if (controls.Cartridge == CartridgeFormat.Spi)
        {
            return (Gpl162xx)DeviceSession.Open(SerialImage(), controls, null).Machine;
        }
        if (controls.Cartridge != CartridgeFormat.Rom)
        {
            var nand = new byte[528];
            "PGandnandn"u8.CopyTo(nand);
            BinaryPrimitives.WriteUInt32LittleEndian(nand.AsSpan(20), 0x300);
            BinaryPrimitives.WriteUInt16LittleEndian(nand.AsSpan(24), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(nand.AsSpan(64), 0xee41); // jump to self
            return new Gpl162xx(nand);
        }
        // Exchanged address lines need a ROM that has them.
        var rom = new byte[(controls.Definition.SwappedRomAddressLines.Contains(23) ? 32 : 8) * 1024 * 1024];
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(2 * 0xfff7), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(2 * 0x9000), 0xee41);
        return (Gpl162xx)DeviceSession.Open(new RomImage(rom), controls, null).Machine;
    }

    public static RomImage SerialImage()
    {
        var flash = new byte[1 << 20];
        "PGpssiipps"u8.CopyTo(flash);
        BinaryPrimitives.WriteUInt32LittleEndian(flash.AsSpan(20), 0x30000);
        flash[24] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(flash.AsSpan(64), 0xee41);
        flash[1024] = 0xff;
        return new RomImage(flash);
    }

    public static HandheldControls Controls(string profile) => DeviceProfileCatalog.LoadDirectory(
        Path.Combine(AppContext.BaseDirectory, "profiles")).Resolve(new RomImage([]), profile);
}
