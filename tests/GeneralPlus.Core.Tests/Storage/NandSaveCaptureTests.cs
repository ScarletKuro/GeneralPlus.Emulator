// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Storage;

public sealed class NandSaveCaptureTests
{
    private const int Clock = 0x0008;
    private const int Data = 0x0010;

    /// <summary>
    /// Firmware may be writing its own save when an automatic one is taken.
    /// That one holds the moment it was taken, and resuming it continues the
    /// write within the same transfer.
    /// </summary>
    [Fact]
    public void ASaveTakenDuringAnEepromWriteResumesTheWrite()
    {
        byte[] image = Image();
        NandSession session = Open(image, null);
        I2cTestMaster firmware = Master(session.Machine);
        firmware.Start();
        Assert.True(firmware.Write(0xa0));
        Assert.True(firmware.Write(0x20));
        Assert.True(firmware.Write(0x12));
        byte[] expected = session.CreateSaveContainer(0);

        SaveCapture capture = session.CaptureSave(0);
        Assert.False(capture.Advance());
        Assert.True(firmware.Write(0x34));
        firmware.Stop();
        byte[] save = capture.Finish();

        Assert.Equal(expected, save);
        Assert.Equal([0x12, 0x34], session.Eeprom.Contents.Slice(0x20, 2).ToArray());
        NandSession resumed = Open(image, save);
        Assert.True(resumed.RestoreSession(), resumed.LastRestoreError);
        Assert.Equal([0x12, 0xff], resumed.Eeprom.Contents.Slice(0x20, 2).ToArray());
        firmware = Master(resumed.Machine);
        Assert.True(firmware.Write(0x34));
        firmware.Stop();
        Assert.Equal(session.Eeprom.Contents.ToArray(), resumed.Eeprom.Contents.ToArray());
    }

    private static NandSession Open(byte[] image, byte[]? save)
    {
        var session = new NandSession(image, save);
        session.Machine.ConnectEeprom(session.Eeprom, clock: 3, data: 4);
        return session;
    }

    // Open-drain lines, driven through the direction register as firmware does.
    private static I2cTestMaster Master(Gpl162xx machine)
    {
        return new I2cTestMaster(
            (clock, data) => machine.Write(0x787a, (ushort)((clock ? 0 : Clock) | (data ? 0 : Data))),
            () => (machine.Read(0x7878) & Data) != 0);
    }

    private static byte[] Image()
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x400);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        return image;
    }
}
