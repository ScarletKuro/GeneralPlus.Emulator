// SPDX-License-Identifier: GPL-2.0-or-later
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

    private static ushort Send(Gpl162xx chip, params byte[] bytes)
    {
        chip.Write(0x7869, 16);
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
