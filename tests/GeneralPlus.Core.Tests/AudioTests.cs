// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Testing;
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
    public void MonoMixProcessesSuccessivePairsAndLeavesTheLastOddSampleUntouched()
    {
        short[] samples = [1234, 0, 0, -2345, 30000, 10000, -30000, -10000, 1000, -1000, 17];

        AudioOutput.CenterMono(samples);

        short[] expected = [1234, 1234, -2345, -2345, 32767, 32767, -32768, -32768, 0, 0, 17];
        Assert.Equal(expected, samples);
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

    // Enabled channels read busy unless left wholly unconfigured: software
    // mode, zero phase and zero volume, which can neither advance nor sound.
    [Theory]
    [InlineData(0x1000, 0, 0, true)]
    [InlineData(0x0000, 0, 0, false)]
    [InlineData(0x0000, 0x011e, 0, true)]
    [InlineData(0x0000, 0, 0x0400, true)]
    public void ChannelStatusReadsIdleOnlyForUnconfiguredChannels(int mode, int panVolume, int phase, bool busy)
    {
        var sound = new SpgSoundProcessor(_ => 0x1234);
        sound.WriteRegister(0x01, (ushort)mode);
        sound.WriteRegister(0x03, (ushort)panVolume);
        sound.WritePhaseRegister(0x04, (ushort)phase);
        sound.WriteControl(0, 0x0001);

        Assert.Equal(busy ? 1 : 0, sound.ReadControl(0x0f));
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
