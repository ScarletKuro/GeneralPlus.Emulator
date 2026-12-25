// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Hosting.Tests;

public sealed class SoundVolumeTests
{
    [Fact]
    public void TheFirstFrameAlreadyPlaysAtTheChosenVolume()
    {
        var volume = new SoundVolume { Gain = 0.25f };
        short[] frame = [1000, 1000, -1000];
        volume.Apply(frame);
        Assert.Equal<short>([250, 250, -250], frame);
    }

    [Fact]
    public void AChangeSpreadsOverOneFrameAndThenHolds()
    {
        var volume = new SoundVolume();
        short[] frame = [1000, 1000, 1000, -1000];
        volume.Apply(frame);
        Assert.Equal<short>([1000, 1000, 1000, -1000], frame);

        volume.Gain = 0;
        volume.Apply(frame);
        Assert.Equal<short>([750, 500, 250, 0], frame);

        frame = [short.MinValue, short.MaxValue];
        volume.Apply(frame);
        Assert.Equal<short>([0, 0], frame);

        volume.Gain = 1;
        volume.Apply(frame);
        frame = [short.MinValue, short.MaxValue];
        volume.Apply(frame);
        Assert.Equal([short.MinValue, short.MaxValue], frame);
    }
}
