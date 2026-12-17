// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Audio;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class AudioTests
{
    [Theory]
    [InlineData(1234, 0, 1234)]
    [InlineData(0, -2345, -2345)]
    [InlineData(30000, 10000, 32767)]
    [InlineData(-30000, -10000, -32768)]
    [InlineData(1000, -1000, 0)]
    public void MonoMixCombinesChannelsAndSaturates(int left, int right, int expected)
    {
        short[] samples = [(short)left, (short)right];

        AudioOutput.CenterMono(samples);

        Assert.Equal((short)expected, samples[0]);
        Assert.Equal((short)expected, samples[1]);
    }

    [Fact]
    public void MonoMixLeavesIncompletePairUntouched()
    {
        short[] samples = [1, 2, 17];

        AudioOutput.CenterMono(samples);

        Assert.Equal((short)17, samples[2]);
    }

    [Fact]
    public void SoundRegisterWritesApplyVolumeAndPhaseMasks()
    {
        var sound = new SpgSoundProcessor(_ => 0);

        sound.WriteRegister(3, 0xffff);
        sound.WritePhaseRegister(0, 0xffff);

        Assert.Equal((ushort)0x7f7f, sound.ReadRegister(3));
        Assert.Equal((ushort)7, sound.ReadPhaseRegister(0));
    }

    [Fact]
    public void ChannelStatusReportsOnlyChannelsPlayingFromMemory()
    {
        var sound = new SpgSoundProcessor(_ => 0x1234);
        // Channel 0 plays one-shot from memory; channel 1 is in software mode.
        sound.WriteRegister(0x01, 0x1000);
        sound.WriteControl(0, 0x0003);

        Assert.Equal(0x0001, sound.ReadControl(0x0f));
    }

    [Fact]
    public void SoftwareWaveProducesSignedStereoOutput()
    {
        var sound = new SpgSoundProcessor(_ => 0);
        sound.WriteControl(1, 127);
        sound.WriteControl(0x0d, 0xc0);
        sound.WriteControl(0x10, 0xc000);
        sound.WriteControl(0x11, 0x4000);

        sound.Tick();

        Assert.Equal(4064, sound.LeftSample);
        Assert.Equal(-4064, sound.RightSample);
    }

    [Fact]
    public void SleepingDeviceSilencesDacOutput()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x78f0, 0x6800);
        machine.Bus.Write(0x78f1, 0x1234);
        machine.Bus.Write(0x78e2, 0xf448);
        machine.Bus.Write(0x78e0, 0x2060);
        machine.Advance(6000);
        Assert.Equal((short)0x1234, machine.Audio[^2]);

        machine.Bus.Write(0x780d, 0x500a);
        machine.Advance(1000);

        Assert.Equal((short)0, machine.Audio[^2]);
        Assert.Equal((short)0, machine.Audio[^1]);
    }
}
