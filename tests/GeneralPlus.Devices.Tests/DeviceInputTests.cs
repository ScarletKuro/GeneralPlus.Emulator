// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class DeviceInputTests
{
    // A joystick may wire one axis, a rocker: only its directions have slots and drive
    // contacts, labels may name them, and the button with the power input wakes the board.
    [Fact]
    public void AnUpDownRockerWiresOnlyItsAxis()
    {
        HandheldControls controls = TestMachine.Controls("scsa-d-ark");
        var machine = TestMachine.Create("scsa-d-ark");
        var inputs = new DeviceInputs(machine, controls);

        Assert.True(controls.VerticalOnly);
        Assert.False(controls.HorizontalOnly);
        Assert.Null(controls.SlotAction(4));
        Assert.Equal("direction.up", controls.SlotAction(6));
        Assert.Equal(["Previous", "Next"], [controls.DirectionLabel(2), controls.DirectionLabel(3)]);

        ushort idle = machine.Buttons[2];
        inputs.SetDirection(0, true);
        Assert.Equal(idle, machine.Buttons[2]);
        inputs.SetDirection(2, true);
        Assert.Equal(0, machine.Buttons[2] & 0x40);
        inputs.Release();
        Assert.Equal(idle, machine.Buttons[2]);

        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([("gpl951xx/board.json", """
            {"id":"half-rocker","name":"Half rocker","isDefault":true,
             "buttons":{"A":[{"port":"C","bit":4,"activeLow":true}]},
             "directions":{"up":[{"port":"C","bit":6,"activeLow":true}]}}
            """)]));
    }

    [Fact]
    public void ScreenContactPreservesFastSwipeOrderAndReleaseClearsPendingContacts()
    {
        var machine = TestMachine.Create("tamagotchi-smart");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("tamagotchi-smart"));
        inputs.Apply(new InputCommand("touch.region", 1));
        inputs.Apply(new InputCommand("touch.region", 2));
        inputs.Apply(new InputCommand("touch.region", 0));
        Assert.Equal(1 << 10, machine.CapacitiveTouchMask);
        Assert.NotNull(inputs.Touch);
        inputs.Touch.Sample(machine, machine.Cycles + (Gpl951xx.FrameCycles * 6));
        Assert.Equal(1 << 9, machine.CapacitiveTouchMask);
        inputs.Touch.Sample(machine, machine.Cycles + (Gpl951xx.FrameCycles * 12));
        Assert.Equal(0, machine.CapacitiveTouchMask);
        inputs.Apply(new InputCommand("touch.region", 4));
        inputs.Release();
        inputs.Touch.Sample(machine, machine.Cycles + (Gpl951xx.FrameCycles * 18));
        Assert.Equal(0, machine.CapacitiveTouchMask);
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand("touch.region", 5)));
    }

    [Theory]
    [InlineData(1, 0x0400)]
    [InlineData(2, 0x0200)]
    [InlineData(3, 0x0800)]
    [InlineData(4, 0x0100)]
    public void ScreenQuadrantsMatchTheVisibleContactFeedback(int region, int channelMask)
    {
        var machine = TestMachine.Create("tamagotchi-smart");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("tamagotchi-smart"));
        inputs.SetTouchRegion(region);
        Assert.Equal(channelMask, machine.CapacitiveTouchMask);
    }

    [Fact]
    public void ScreenContactAndMicrophoneAreIndependentAndReleaseTogether()
    {
        var machine = TestMachine.Create("tamagotchi-smart");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("tamagotchi-smart"));
        inputs.SetTouchRegion(4);
        inputs.SetSlot(8, true);
        Assert.Equal(0x0100, machine.CapacitiveTouchMask);
        Assert.Equal(30000, machine.MicrophoneSample);
        inputs.SetSlot(8, false);
        Assert.Equal(0, machine.MicrophoneSample);
        Assert.Equal(0x0100, machine.CapacitiveTouchMask);
        inputs.SetSlot(8, true);
        inputs.Release();
        Assert.Equal(0, machine.MicrophoneSample);
        Assert.Equal(0, machine.CapacitiveTouchMask);
    }

    // A jewel closes its contacts on B5, B6, B7 and F8 (active low, bit n of its value on
    // contact n); the board shows its sideways panel turned upright.
    [Fact]
    public void JewelsCloseTheirContactPattern()
    {
        var machine = TestMachine.Create("design-palette");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("design-palette"));
        Assert.Equal(270, machine.DisplayRotation);

        inputs.Apply(new InputCommand("selector.select", 6));
        Assert.Equal(0x80, machine.Bus.Read(0x7868) & 0xe0);
        Assert.Equal(0x100, machine.Bus.Read(0x7888) & 0x100);
        inputs.Apply(new InputCommand("selector.select", 1));
        Assert.Equal(0, machine.Bus.Read(0x7868) & 0xe0);
        Assert.Equal(0, machine.Bus.Read(0x7888) & 0x100);
        inputs.Apply(new InputCommand("selector.select", 0));
        Assert.Equal(0xe0, machine.Bus.Read(0x7868) & 0xe0);
        Assert.Equal(0x100, machine.Bus.Read(0x7888) & 0x100);
    }

    // The internal display's size comes from the game, so configuring the board again, as
    // sessions do after restoring a checkpoint, keeps the size and picture.
    [Fact]
    public void ConfiguringTheBoardKeepsTheGamesDisplaySizeAndPicture()
    {
        HandheldControls controls = TestMachine.Controls("arcade-galaga");
        var machine = TestMachine.Create("arcade-galaga");
        machine.Bus.Memory[0x7051] = 239;
        machine.Bus.Memory[0x7055] = 319;
        machine.Render();
        Array.Fill(machine.Pixels, 0xff123456u);

        controls.ConfigureHardware(machine);
        Assert.Equal((320, 240), (machine.PixelWidth, machine.PixelHeight));
        Assert.All(machine.Pixels, pixel => Assert.Equal(0xff123456u, pixel));

        byte[] checkpoint = machine.CreateCheckpoint();
        var restored = TestMachine.Create("arcade-galaga");
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        controls.ConfigureHardware(restored);
        Assert.Equal((320, 240), (restored.PixelWidth, restored.PixelHeight));
    }

    [Fact]
    public void MicrophoneCanBeHeldOrDrivenWithSignedLevels()
    {
        var machine = TestMachine.Create("monster-ball");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("monster-ball"));
        inputs.Apply(new InputCommand("microphone"));
        Assert.Equal(30000, machine.MicrophoneSample);
        inputs.Apply(new InputCommand("microphone.level", -100));
        Assert.Equal(-100, machine.MicrophoneSample);
        inputs.Apply(new InputCommand("release"));
        Assert.Equal(0, machine.MicrophoneSample);
    }

    [Fact]
    public void SwordIdentityAndPartialDepthUseTimedEncoder()
    {
        var machine = TestMachine.Create("kenshi-no-michi");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("kenshi-no-michi"));
        inputs.Apply(new InputCommand("sword.select", 2));
        inputs.Apply(new InputCommand("sword.depth", 8));
        for (int frame = 0; frame < 10; frame++)
        {
            machine.RunFrame();
        }
        Assert.NotNull(inputs.Sword);
        Assert.Equal(2, inputs.Sword.Sword);
        Assert.Equal(8, inputs.Sword.Depth);
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand("sword.select", 3)));
        inputs.Apply(new InputCommand("sword.depth", 0));
        for (int frame = 0; frame < 3; frame++)
        {
            machine.RunFrame();
        }
        Assert.Equal(0, inputs.Sword.Depth);
    }

    [Fact]
    public void RotaryDirectionsDriveTimedContactsAndReleaseStopsThem()
    {
        var machine = TestMachine.Create("sumikko-gacha");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("sumikko-gacha"));
        inputs.Apply(new InputCommand("direction.right"));
        Assert.NotNull(inputs.Rotary);
        Assert.Equal(1, inputs.Rotary.Direction);
        machine.RunFrame();
        inputs.Apply(new InputCommand("direction.right", 0));
        Assert.Equal(0, inputs.Rotary.Direction);
        inputs.Apply(new InputCommand("rotary.direction", -1));
        Assert.Equal(-1, inputs.Rotary.Direction);
        inputs.Apply(new InputCommand("release"));
        Assert.Equal(0, inputs.Rotary.Direction);
    }

    [Fact]
    public void PointerTurnsHaveFiniteDistanceAndMeasuredSpeed()
    {
        var slowMachine = TestMachine.Create("sumikko-gacha");
        var fastMachine = TestMachine.Create("sumikko-gacha");
        var slow = new DeviceInputs(slowMachine, TestMachine.Controls("sumikko-gacha"));
        var fast = new DeviceInputs(fastMachine, TestMachine.Controls("sumikko-gacha"));
        slow.SetRotarySpeed(12);
        fast.SetRotarySpeed(120);
        slow.TurnRotary(12);
        fast.TurnRotary(12);
        Assert.NotNull(slow.Rotary);
        Assert.NotNull(fast.Rotary);
        for (int step = 0; step <= 30; step++)
        {
            ulong cycles = (ulong)step * Gpl951xx.TimebaseHz / 120;
            slow.Rotary.Sample(slowMachine, cycles);
            fast.Rotary.Sample(fastMachine, cycles);
        }
        Assert.InRange(slow.Rotary.Position, 3, 4);
        Assert.Equal(12, fast.Rotary.Position);
        for (int step = 31; step <= 240; step++)
        {
            ulong cycles = (ulong)step * Gpl951xx.TimebaseHz / 120;
            slow.Rotary.Sample(slowMachine, cycles);
            fast.Rotary.Sample(fastMachine, cycles);
        }
        Assert.Equal(12, slow.Rotary.Position);
        Assert.Equal(12, fast.Rotary.Position);
        fast.TurnRotary(-12);
        fast.Rotary.Sample(fastMachine, Gpl951xx.TimebaseHz * 3);
        fast.Release();
        // Stopped one edge in, the handle still goes on to the next detent and no further.
        Run(fast.Rotary, fastMachine, 4, 1);
        Assert.Equal(8, fast.Rotary.Position);
    }

    [Theory]
    [InlineData(0.05, 1)]
    [InlineData(0.45, 1)]
    [InlineData(0.55, 2)]
    [InlineData(1.05, 4)]
    public void AHeldTurningKeyMovesByWholeClicks(double seconds, int clicks)
    {
        var machine = TestMachine.Create("sumikko-gacha");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("sumikko-gacha"));
        Assert.NotNull(inputs.Rotary);
        inputs.Apply(new InputCommand("direction.left"));
        Run(inputs.Rotary, machine, 1, seconds);
        inputs.Apply(new InputCommand("direction.left", 0));
        Run(inputs.Rotary, machine, 3, 1);
        Assert.Equal(-4 * clicks, inputs.Rotary.Position);
        inputs.TurnHandle(clicks);
        Run(inputs.Rotary, machine, 5, 1);
        Assert.Equal(0, inputs.Rotary.Position);
    }

    private static void Run(RotaryInput rotary, Gpl951xx machine, int start, double seconds)
    {
        for (int step = 0; step < seconds * 480; step++)
        {
            rotary.Sample(machine, ((ulong)start * Gpl951xx.TimebaseHz) + ((ulong)step * Gpl951xx.TimebaseHz / 480));
        }
    }

    /// <summary>
    /// A callback on every sample tick keeps the CPU from skipping waits, so a
    /// wheel asks for it only until it rests on a detent.
    /// </summary>
    [Fact]
    public void AStillWheelNeedsNoSampling()
    {
        var machine = TestMachine.Create("sumikko-gacha");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("sumikko-gacha"));
        Assert.NotNull(inputs.Rotary);
        Assert.Null(machine.SampleInputs);
        inputs.TurnHandle(2);
        Assert.NotNull(machine.SampleInputs);
        RunUntilStill();
        Assert.Equal(8, inputs.Rotary.Position);

        inputs.Apply(new InputCommand("direction.left"));
        machine.RunFrame();
        inputs.Apply(new InputCommand("release"));
        RunUntilStill();
        Assert.Equal(4, inputs.Rotary.Position);

        void RunUntilStill()
        {
            for (int frame = 0; frame < 30 && machine.SampleInputs is not null; frame++)
            {
                machine.RunFrame();
            }
            Assert.Null(machine.SampleInputs);
        }
    }

    /// <summary>A save can hold the contacts at a phase the new model does not start at.</summary>
    [Fact]
    public void ConnectingAWheelSetsItsContacts()
    {
        var machine = TestMachine.Create("sumikko-gacha");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("sumikko-gacha"));
        int rest = (machine.Buttons[4] & 1) | (machine.Buttons[5] & 0x8000);
        inputs.TurnRotary(2);
        machine.RunFrame();
        machine.RunFrame();
        Assert.NotEqual(rest, (machine.Buttons[4] & 1) | (machine.Buttons[5] & 0x8000));

        _ = new DeviceInputs(machine, TestMachine.Controls("sumikko-gacha"));

        Assert.Equal(rest, (machine.Buttons[4] & 1) | (machine.Buttons[5] & 0x8000));
    }

    [Fact]
    public void QueuedDirectionChangesPreserveTheMovementBeforeReversing()
    {
        var machine = TestMachine.Create("sumikko-gacha");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("sumikko-gacha"));
        inputs.SetRotarySpeed(120);
        inputs.TurnRotary(4);
        inputs.TurnRotary(-4);
        Assert.NotNull(inputs.Rotary);
        inputs.Rotary.Sample(machine, 0);
        Assert.Equal(1, inputs.Rotary.Position);
        for (int step = 1; step <= 8; step++)
        {
            inputs.Rotary.Sample(machine, (ulong)step * Gpl951xx.TimebaseHz / 120);
        }
        Assert.Equal(0, inputs.Rotary.Position);
    }

    /// <summary>
    /// A recording started after the encoder has turned replays like one from
    /// fresh models: the reset returns the phase and edge timing that
    /// checkpoints do not hold.
    /// </summary>
    [Fact]
    public void ResetEncoderReplaysLikeAFreshOne()
    {
        var recorded = TestMachine.Create("sumikko-gacha");
        var recording = new DeviceInputs(recorded, TestMachine.Controls("sumikko-gacha"));
        recording.Apply(new InputCommand("rotary.direction", 1));
        // Turn one and a half edges, so the phase is off its start and an edge is pending.
        ulong turned = recorded.Cycles + (Gpl951xx.TimebaseHz / 120 * 3 / 2);
        while (recorded.Cycles < turned)
        {
            recorded.StepInstruction();
        }
        recording.ResetHostModels();
        var replayed = TestMachine.Create("sumikko-gacha");
        Assert.True(replayed.TryRestoreCheckpoint(recorded.CreateCheckpoint(), out string? error), error);
        var replaying = new DeviceInputs(replayed, TestMachine.Controls("sumikko-gacha"));

        foreach ((Gpl951xx machine, DeviceInputs inputs) in new[] { (recorded, recording), (replayed, replaying) })
        {
            inputs.Apply(new InputCommand("rotary.direction", 1));
            machine.RunFrame();
            machine.RunFrame();
        }

        Assert.Equal(recorded.CreateDiagnosticState(), replayed.CreateDiagnosticState());
    }

    [Fact]
    public void EveryConfiguredDeviceSupportsItsDeclaredSemanticActions()
    {
        foreach (HandheldControls controls in DeviceProfileCatalog.LoadDirectory(
            Path.Combine(AppContext.BaseDirectory, "profiles")).Profiles)
        {
            IMachine machine = controls.Family == ChipFamily.Gpl162xx
                ? TestMachine.CreateGpl162xx(controls)
                : TestMachine.Create(controls.Id);
            var inputs = new DeviceInputs(machine, controls);
            inputs.Apply(new InputCommand("button." + controls.ButtonId(0)));
            inputs.Apply(new InputCommand("button." + controls.ButtonId(0), 0));
            if (controls.Motion is not null)
            {
                inputs.Apply(new InputCommand("direction.left"));
                inputs.Apply(new InputCommand("motion.shake"));
                machine.RunFrame();
                if (controls.HandMoved)
                {
                    inputs.Apply(new InputCommand("motion.throw"));
                    inputs.Apply(new InputCommand("motion.jump"));
                }
            }
            if (controls.Selector is not null)
            {
                Assert.NotNull(controls.Selector);
                inputs.Apply(new InputCommand("selector.select", controls.Selector.Choices.Length - 1));
            }
            inputs.Apply(new InputCommand("release"));
        }
    }

    [Theory]
    [InlineData("motion.shake", 1)]
    [InlineData("microphone", 1)]
    [InlineData("sword.depth", 1)]
    [InlineData("selector.select", 0)]
    [InlineData("button.B", 2)]
    public void UnsupportedOrMalformedInputsFailExplicitly(string action, int value)
    {
        var machine = TestMachine.Create();
        var inputs = new DeviceInputs(machine, TestMachine.Controls("chiikawa"));
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand(action, value)));
    }

    [Fact]
    public void SwordIdentityCannotChangeWhileInserted()
    {
        var machine = TestMachine.Create("kenshi-no-michi");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("kenshi-no-michi"));
        inputs.HoldSword(true);
        for (int frame = 0; frame < 30; frame++)
        {
            machine.RunFrame();
        }

        Assert.False(inputs.TrySelectSword(2));
        Assert.NotNull(inputs.Sword);
        Assert.Equal(1, inputs.Sword.Sword);
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand("sword.select", 2)));
    }

    [Fact]
    public void FastTappingDoesNotKeepTouchingAfterThePlayerStops()
    {
        var machine = TestMachine.Create("tamagotchi-smart");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("tamagotchi-smart"));
        // Ten taps a second for ten seconds, faster than the 200 ms dwell.
        for (int frame = 0; frame < 300; frame++)
        {
            if (frame % 3 == 0)
            {
                inputs.SetTouchRegion(1);
            }
            else if (frame % 3 == 1)
            {
                inputs.SetTouchRegion(0);
            }
            machine.RunFrame();
        }
        int lastChange = 0;
        ushort previous = machine.CapacitiveTouchMask;
        for (int frame = 1; frame <= 30 * 60; frame++)
        {
            machine.RunFrame();
            if (machine.CapacitiveTouchMask != previous)
            {
                previous = machine.CapacitiveTouchMask;
                lastChange = frame;
            }
        }

        // At most one gesture is still pending: four dwells, about 0.8 s.
        Assert.True(lastChange <= 24, $"touch kept changing for {lastChange} frames after the last tap");
        Assert.Equal(0, machine.CapacitiveTouchMask);
    }

    [Fact]
    public void SwipeAcrossThreeRegionsReachesTheFirmwareInOrder()
    {
        var machine = TestMachine.Create("tamagotchi-smart");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("tamagotchi-smart"));
        ulong start = machine.Cycles;
        // Upper left, upper right, lower right, lift: all before the first dwell ends.
        inputs.SetTouchRegion(1);
        inputs.SetTouchRegion(2);
        inputs.SetTouchRegion(4);
        inputs.SetTouchRegion(0);
        var seen = new List<int> { machine.CapacitiveTouchMask };
        Assert.NotNull(inputs.Touch);
        for (ulong step = 1; step <= 3; step++)
        {
            inputs.Touch.Sample(machine, start + (TouchInput.Dwell(machine) * step));
            seen.Add(machine.CapacitiveTouchMask);
        }

        Assert.Equal([1 << 10, 1 << 9, 1 << 8, 0], seen);
    }
}
