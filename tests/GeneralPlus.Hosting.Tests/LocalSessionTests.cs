// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Hosting.Tests;

public sealed class LocalSessionTests
{
    [Fact]
    public void ProfileChangesRestartHardwareKeepFlashAndSurviveSaveImportAndReopen()
    {
        string directory = Path.Combine(Path.GetTempPath(), "profile-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var rom = new byte[0x100000];
            Array.Fill(rom, byte.MaxValue);
            "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(rom);
            BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x7c), 0x9040);
            BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(0x80), 0xee41);
            DeviceProfileCatalog catalog = DeviceProfileCatalog.Load([
                ("gpl951xx/default.json", """
                {"id":"square","name":"Square board","isDefault":true,
                 "buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
                """),
                ("gpl951xx/wide.json", """
                {"id":"wide","name":"Wide board",
                 "buttons":{"A":[{"port":"B","bit":1,"activeLow":true}]},
                 "display":{"width":160,"height":128,"externalLcd":true}}
                """)]);
            LocalSession session = LocalSession.Open(directory, "board.bin", new RomImage(rom), catalog, "square");
            var machine = Assert.IsType<Gpl951xx>(session.Machine);
            session.Machine.RunFrame();
            machine.Bus.Memory[0x50] = 0x1234;
            SpiFlash flash = machine.Bus.Flash;
            flash.Begin(6);
            flash.Begin(2);
            flash.Transfer(1);
            flash.Transfer(0);
            flash.Transfer(0);
            flash.Transfer(0x5a);
            flash.Begin(0);
            session.Inputs.SetButton(0, true);

            session.SelectProfile(catalog.Resolve(new RomImage(rom), "wide"));

            Assert.Equal(0ul, session.Machine.Frames);
            Assert.Equal((ushort)0, machine.Bus.Memory[0x50]);
            Assert.Equal(160, session.Machine.PixelWidth);
            Assert.Equal(0x5a, flash.Data.Span[0x10000]);
            Assert.NotEqual(0, session.Machine.Buttons[1] & 2);
            session.Machine.RunFrame();
            byte[] save = session.Save();

            LocalSession reopened = LocalSession.Open(directory, "board.bin", new RomImage(rom), catalog, "wide");
            Assert.Equal("wide", reopened.Controls.Id);
            Assert.True(reopened.Resumed);
            Assert.Equal(1ul, reopened.Machine.Frames);
            Assert.Equal(0x5a, Assert.IsType<Gpl951xx>(reopened.Machine).Bus.Flash.Data.Span[0x10000]);
            LocalSession imported = LocalSession.Open(directory, "board.bin", new RomImage(rom), catalog, "wide", save);
            Assert.Equal("wide", imported.Controls.Id);
            Assert.True(imported.Resumed);

            // As when the player says later which device the ROM is from.
            LocalSession other = LocalSession.Open(directory, "board.bin", new RomImage(rom), catalog, "square");
            Assert.Equal("square", other.Controls.Id);
            Assert.False(other.Resumed);
            Assert.Equal(0x5a, Assert.IsType<Gpl951xx>(other.Machine).Bus.Flash.Data.Span[0x10000]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
