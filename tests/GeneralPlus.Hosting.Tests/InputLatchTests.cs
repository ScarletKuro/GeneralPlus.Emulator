// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Hosting.Tests;

public sealed class InputLatchTests
{
    [Fact]
    public void ATapBetweenTwoFramesIsDownForOneFrame()
    {
        var latch = new InputLatch();
        latch.Set(2, true);
        latch.Set(2, false);
        Assert.Equal(4u, latch.TakeFrameState());
        Assert.Equal(0u, latch.TakeFrameState());
    }

    [Fact]
    public void AHeldInputStaysDownUntilReleasedOrCleared()
    {
        var latch = new InputLatch();
        latch.Set(0, true);
        latch.Set(31, true);
        Assert.Equal(0x80000001u, latch.TakeFrameState());
        Assert.Equal(0x80000001u, latch.TakeFrameState());
        latch.Set(0, false);
        Assert.Equal(0x80000000u, latch.TakeFrameState());
        latch.Clear();
        Assert.Equal(0u, latch.TakeFrameState());
    }
}
