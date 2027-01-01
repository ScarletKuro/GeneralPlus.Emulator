// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Devices.Tests.Sessions;

public sealed class SerialFlashSessionTests
{
    [Theory]
    [InlineData(CheckpointPolicy.RequireResume)]
    [InlineData(CheckpointPolicy.ColdBoot)]
    public void ProgrammedBytesSurviveBothResumeAndRestart(CheckpointPolicy policy)
    {
        RomImage image = TestMachine.SerialImage();
        HandheldControls controls = TestMachine.Controls("plarail-shinkansen-plus");
        DeviceSession session = DeviceSession.Open(image, controls, null);
        var chip = (Gpl162xx)session.Machine;
        chip.Write(0x30100, 0x1234);
        Send(chip, 6);
        Send(chip, 0x12, 0, 0, 4, 0, 0x5a);
        byte[] save = session.CreateSaveContainer(null);
        DeviceSession opened = DeviceSession.Open(image, controls, save, policy);
        var restored = (Gpl162xx)opened.Machine;
        Assert.Equal(policy == CheckpointPolicy.RequireResume, opened.Resumed);
        Assert.Equal(opened.Resumed ? 0x1234 : 0, restored.Read(0x30100));
        Assert.Equal(0x5a, Send(restored, 0x13, 0, 0, 4, 0, 0));
        Assert.Equal(0xff, image.Contents[1024]);
    }

    /// <summary>A later version may not read this checkpoint any more, but the player's progress stays.</summary>
    [Fact]
    public void ProgrammedBytesOutliveACheckpointThatCannotBeRestored()
    {
        RomImage image = TestMachine.SerialImage();
        HandheldControls controls = TestMachine.Controls("plarail-shinkansen-plus");
        DeviceSession session = DeviceSession.Open(image, controls, null);
        var chip = (Gpl162xx)session.Machine;
        Send(chip, 6);
        Send(chip, 0x12, 0, 0, 4, 0, 0x5a);
        const int storage = 4 + 4096;
        byte[] save = [.. session.CreateSaveContainer(null).AsSpan(0, 48 + storage)];
        save = [.. save, .. SHA256.HashData(save)];
        DeviceSession opened = DeviceSession.Open(image, controls, save);
        Assert.False(opened.Resumed);
        Assert.Equal(0x5a, Send((Gpl162xx)opened.Machine, 0x13, 0, 0, 4, 0, 0));
        save[48] = 0xff;
        save[49] = 0xff;
        SHA256.HashData(save.AsSpan(..^32)).CopyTo(save.AsSpan(^32..));
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(image, controls, save));
    }

    /// <summary>Firmware can be saved while it rewrites the sector it boots from.</summary>
    [Fact]
    public void ASaveWithAnErasedBootSectorResumesButDoesNotStart()
    {
        RomImage image = TestMachine.SerialImage();
        HandheldControls controls = TestMachine.Controls("plarail-shinkansen-plus");
        DeviceSession session = DeviceSession.Open(image, controls, null);
        var chip = (Gpl162xx)session.Machine;
        chip.Write(0x30100, 0x1234);
        Send(chip, 6);
        Send(chip, 0x21, 0, 0, 0, 0);
        byte[] save = session.CreateSaveContainer(null);
        DeviceSession opened = DeviceSession.Open(image, controls, save);
        Assert.True(opened.Resumed);
        Assert.Equal(0x1234, opened.Machine.Peek(0x30100));
        Assert.Equal(0xff, Send((Gpl162xx)opened.Machine, 0x13, 0, 0, 0, 0, 0));
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(image, controls, save, CheckpointPolicy.ColdBoot));
    }

    /// <summary>Hosts accept the largest save a game can make: every sector rewritten with data that does not compress.</summary>
    [Fact]
    public void ASaveOfACompletelyRewrittenFlashIsWithinTheSizeHostsAccept()
    {
        var contents = new byte[SpiFlash.MaximumCapacity];
        TestMachine.SerialImage().Contents.CopyTo(contents, 0);
        var image = new RomImage(contents);
        HandheldControls controls = TestMachine.Controls("plarail-shinkansen-plus");
        byte[] header = DeviceSession.Open(image, controls, null).CreateSaveContainer(null)[..48];
        const int sectors = SpiFlash.MaximumCapacity / 4096;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), sectors * 4100);
        var storage = new byte[sectors * 4100];
        new Random(1).NextBytes(storage);
        contents.AsSpan(0, 1024).CopyTo(storage.AsSpan(4));
        for (int sector = 0; sector < sectors; sector++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(storage.AsSpan(sector * 4100), sector);
        }
        byte[] save = [.. header, .. storage];
        save = [.. save, .. SHA256.HashData(save)];
        byte[] again = DeviceSession.Open(image, controls, save).CreateSaveContainer(null);
        Assert.InRange(again.Length, SpiFlash.MaximumCapacity, SaveFile.MaximumSize);
        Assert.True(DeviceSession.Open(image, controls, again).Resumed);
    }

    private static ushort Send(Gpl162xx chip, params byte[] bytes)
    {
        chip.Write(0x7869, 16);
        chip.Write(0x786b, 16);
        chip.Write(0x786a, 16);
        chip.Write(0x7869, 0);
        ushort reply = 0;
        foreach (byte value in bytes)
        {
            chip.Write(0x7942, value);
            reply = chip.Read(0x7944);
        }
        return reply;
    }
}
