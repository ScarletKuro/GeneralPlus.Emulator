// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Hosting.Tests;

public sealed class InputLatchTests
{
    private readonly InputLatch _latch = new();

    public InputLatchTests()
    {
        _latch.TakeFrame(1000);
    }

    [Fact]
    public void ChangesKeepTheirPlaceInTheFrame()
    {
        _latch.Set(0, true, 1025);
        _latch.Set(31, true, 1075);
        Assert.Equal([new InputChange(0, true, 0.25), new InputChange(31, true, 0.75)], _latch.TakeFrame(1100));
        Assert.Empty(_latch.TakeFrame(1200));
        _latch.Set(0, false, 1250);
        Assert.Equal([new InputChange(0, false, 0.5)], _latch.TakeFrame(1300));
    }

    [Fact]
    public void ATapWithinAFrameLastsOneFrame()
    {
        _latch.Set(2, true, 1050);
        _latch.Set(2, false, 1060);
        Assert.Equal([new InputChange(2, true, 0.5)], _latch.TakeFrame(1100));
        _latch.Set(3, true, 1110);
        _latch.Set(4, true, 1190);
        Assert.Equal([new InputChange(3, true, 0.1), new InputChange(2, false, 0.5), new InputChange(4, true, 0.9)],
            _latch.TakeFrame(1200));
        Assert.Empty(_latch.TakeFrame(1300));
    }

    [Fact]
    public void ATapAcrossTwoFramesLastsOneFrame()
    {
        _latch.Set(2, true, 1090);
        _latch.TakeFrame(1100);
        _latch.Set(2, false, 1110);
        Assert.Equal([new InputChange(2, false, 0.9)], _latch.TakeFrame(1200));
    }

    [Theory]
    [InlineData(1070)]
    [InlineData(1120)]
    public void APressWhileATapStillCountsJoinsIt(long second)
    {
        _latch.Set(2, true, 1050);
        _latch.Set(2, false, 1060);
        if (second < 1100)
        {
            _latch.Set(2, true, second);
        }
        Assert.Single(_latch.TakeFrame(1100));
        if (second >= 1100)
        {
            _latch.Set(2, true, second);
        }
        Assert.Empty(_latch.TakeFrame(1200));
        _latch.Set(2, false, 1280);
        Assert.Equal([new InputChange(2, false, 0.8)], _latch.TakeFrame(1300));
    }

    [Fact]
    public void ALaterPressFollowsTheTapsRelease()
    {
        _latch.Set(2, true, 1050);
        _latch.Set(2, false, 1060);
        _latch.TakeFrame(1100);
        _latch.Set(2, true, 1180);
        Assert.Equal([new InputChange(2, false, 0.5), new InputChange(2, true, 0.8)], _latch.TakeFrame(1200));
    }

    [Fact]
    public void RepeatsAndClearedInputsChangeNothing()
    {
        _latch.Set(2, true, 1050);
        _latch.Set(2, true, 1060);
        Assert.Single(_latch.TakeFrame(1100));
        _latch.Clear();
        _latch.Set(2, false, 1150);
        Assert.Empty(_latch.TakeFrame(1200));
    }

    [Fact]
    public void TimesOutsideTheFrameStayWithinIt()
    {
        _latch.Set(0, true, 900);
        _latch.Set(1, true, 1200);
        Assert.Equal([new InputChange(0, true, 0), new InputChange(1, true, 1)], _latch.TakeFrame(1100));
    }

    [Fact]
    public void APressBeforeADelayedReleaseKeepsTheInputDown()
    {
        _latch.Set(2, true, 1090);
        _latch.TakeFrame(1100);
        _latch.Set(2, false, 1110);
        _latch.Set(2, true, 1120);
        Assert.Empty(_latch.TakeFrame(1200));
        _latch.Set(2, false, 1250);
        Assert.Equal([new InputChange(2, false, 0.5)], _latch.TakeFrame(1300));
    }

    [Fact]
    public void AReleaseIsDelayedOnlyInTheFrameAfterThePress()
    {
        _latch.Set(2, true, 1090);
        _latch.TakeFrame(1100);
        Assert.Empty(_latch.TakeFrame(1200));
        _latch.Set(2, false, 1210);
        Assert.Equal([new InputChange(2, false, 0.1)], _latch.TakeFrame(1300));
    }

    [Fact]
    public void AnySequenceAlternatesLastsAFrameAndEndsAsHeld()
    {
        var random = new Random(1);
        long time = 1000;
        long frame = 1000;
        bool held = false;
        bool down = false;
        double pressed = 0;
        for (int count = 1; count < 20000; count++)
        {
            frame += 100;
            while (time < frame)
            {
                held = !held;
                _latch.Set(2, held, time);
                time += random.Next(1, random.Next(2) == 0 ? 40 : 400);
            }
            foreach (InputChange change in _latch.TakeFrame(frame))
            {
                Assert.NotEqual(down, change.Down);
                down = change.Down;
                double at = count + change.Position;
                Assert.True(down || at >= pressed + 1 - 1e-9, $"released after {at - pressed} frames");
                pressed = down ? at : pressed;
            }
            // Only a press of this very frame may still be waiting for its release.
            Assert.True(down == held || (down && pressed >= count), $"frame {count}");
        }
    }
}
