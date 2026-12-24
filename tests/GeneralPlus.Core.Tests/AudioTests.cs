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
        short[] mono = new short[1];

        AudioOutput.MixMono([(short)left, (short)right], mono);

        Assert.Equal((short)expected, mono[0]);
    }

    [Fact]
    public void MonoMixTakesSuccessivePairs()
    {
        short[] mono = new short[5];

        AudioOutput.MixMono([1234, 0, 0, -2345, 30000, 10000, -30000, -10000, 1000, -1000], mono);

        short[] expected = [1234, -2345, 32767, -32768, 0];
        Assert.Equal(expected, mono);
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

    // A channel enabled without being set up has a zero envelope, and stops at
    // its first envelope step; one with a level plays on.
    [Theory]
    [InlineData(0, false)]
    [InlineData(0x7f, true)]
    public void ChannelWithoutAnEnvelopeLevelStops(int level, bool busy)
    {
        var sound = new SpgSoundProcessor(_ => 0x7e00);
        sound.WriteRegister(0x04, 0x7f00);
        sound.WriteRegister(0x05, (ushort)level);
        sound.WriteRegister(0x06, 0x00ff);
        sound.WriteControl(0x15, 0);
        sound.WriteControl(0, 0x0001);
        Assert.Equal(1, sound.ReadControl(0x0f));

        Run(sound, 5000);

        Assert.Equal(busy ? 1 : 0, sound.ReadControl(0x0f));
        Assert.Equal(busy ? 0 : 1, sound.ReadControl(0x0b) & 1);
    }

    // One of sixteen channels at full scale is 1/16, 1/4, 1 or 2 of the range.
    [Theory]
    [InlineData(0, 1984, false)]
    [InlineData(1, 7938, false)]
    [InlineData(2, 31753, false)]
    [InlineData(3, 32767, true)]
    public void VolumeSelectionScalesAChannelAndReportsSaturation(int selection, int expected, bool saturated)
    {
        SpgSoundProcessor sound = CreateSteadyChannel((selection << 6) | 0x0200, 0, 0);

        Run(sound, 10);

        Assert.InRange(sound.LeftSample, expected - 2, expected + 2);
        Assert.Equal(saturated, (sound.ReadControl(0x0d) & 0x8000) != 0);
    }

    [Fact]
    public void SaturationIsClearedByWritingOne()
    {
        SpgSoundProcessor sound = CreateSteadyChannel(0x02c0, 0, 0);
        Run(sound, 10);
        sound.WriteControl(0x0d, 0x0200);
        Assert.Equal(0x8200, sound.ReadControl(0x0d));

        sound.WriteControl(0x0d, 0x8200);

        Assert.Equal(0x0200, sound.ReadControl(0x0d));
    }

    // Peak detection, attack within a few milliseconds. The level above the
    // threshold, in 1/128 of all channels, is divided by the ratio.
    [Theory]
    [InlineData(0x8407, 32512)]
    [InlineData(0x8207, 16256)]
    [InlineData(0x8200, 40000)]
    [InlineData(0x8205, 23005)]
    [InlineData(0xc002, 40000)]
    public void CompressorHoldsTheMixAtItsRatio(int settings, int expected)
    {
        SpgSoundProcessor sound = CreateSteadyChannel(0x0ac0, settings | 8, 0x02ff);

        Run(sound, 2000);

        int limit = Math.Min(expected, short.MaxValue);
        Assert.InRange(sound.LeftSample, limit - 20, Math.Min(limit + 20, (int)short.MaxValue));
    }

    // The release time is a sweep over the whole range: 1.5 ms per unit.
    [Theory]
    [InlineData(0x0201, 7441)]
    [InlineData(0x02ff, 2115)]
    public void CompressorRecoversOverTheReleaseTime(int times, int expected)
    {
        SpgSoundProcessor sound = CreateSteadyChannel(0x0ac0, 0x820f, times);
        Run(sound, 2000);
        // About an eighth of the level is below the threshold.
        sound.WriteRegister(0x03, 0x400f);

        Run(sound, 480);

        Assert.InRange(sound.LeftSample, expected - 50, expected + 50);
    }

    private static SpgSoundProcessor CreateSteadyChannel(int control, int compressor, int times)
    {
        var sound = new SpgSoundProcessor(_ => 0);
        sound.WriteControl(0x01, 0x7f);
        sound.WriteControl(0x0d, (ushort)control);
        sound.WriteControl(0x0e, (ushort)compressor);
        sound.WriteControl(0x1a, (ushort)times);
        sound.WriteControl(0x15, 0x0001);
        sound.WriteRegister(0x03, 0x007f);
        sound.WriteRegister(0x05, 0x007f);
        sound.WriteRegister(0x0b, 0xffff);
        sound.WriteRegister(0x09, 0xffff);
        sound.WriteControl(0, 0x0001);
        return sound;
    }

    private static void Run(SpgSoundProcessor sound, int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            sound.Tick();
        }
    }

    // The software channel joins the output directly, past the volume settings.
    [Fact]
    public void SoftwareWaveProducesSignedStereoOutput()
    {
        var sound = new SpgSoundProcessor(_ => 0);
        sound.WriteControl(1, 127);
        sound.WriteControl(0x0d, 0xc0);
        sound.WriteControl(0x10, 0xc000);
        sound.WriteControl(0x11, 0x4000);

        sound.Tick();

        Assert.Equal(0x4000, sound.LeftSample);
        Assert.Equal(-0x4000, sound.RightSample);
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
