// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl162;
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

    private static ushort Send(Gpl162xx chip, params byte[] bytes)
    {
        chip.Write(0x7869, 16);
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
