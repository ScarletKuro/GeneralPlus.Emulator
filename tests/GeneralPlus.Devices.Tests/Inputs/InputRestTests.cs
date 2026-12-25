// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>
/// The machine skips waits up to the time the input models report, so a pin
/// that changes on an earlier sample tick would reach the program late.
/// </summary>
public sealed class InputRestTests
{
    private const ulong SampleTicks = Gpl951xx.TimebaseHz / 48000;

    public static TheoryData<string, string[]> Models => new()
    {
        { "sumikko-gacha", ["direction.left", "direction.right", "rotary.turn", "rotary.speed", "release"] },
        { "sumikko-catch", ["selector.select", "selector.depth", "release"] },
        { "kenshi-no-michi", ["sword.select", "sword.depth", "sword.hold", "release"] },
        { "punirunes-punistarz", ["motion.flip", "finger.contact", "finger.contact", "finger.contact"] },
        { "puni-tapi-chan", ["direction.left", "direction.right", "release"] },
        { "tamagotchi-smart", ["touch.region", "release"] },
        { "tamagotchi-smart", ["motion.activity", "motion.hold", "release"] }
    };

    [Theory]
    [MemberData(nameof(Models))]
    public void PinsKeepTheirLevelsUntilTheReportedTime(string profile, string[] actions)
    {
        Gpl951xx machine = TestMachine.Create(profile);
        var inputs = new DeviceInputs(machine, TestMachine.Controls(profile));
        var random = new Random(1);
        int changes = 0;
        int resting = 0;
        for (int step = 0; step < 150; step++)
        {
            string action = actions[random.Next(actions.Length)];
            int value = action switch
            {
                "rotary.turn" => random.Next(-9, 10),
                "rotary.speed" => random.Next(20, 400),
                "selector.select" or "selector.depth" => random.Next(3),
                "touch.region" => random.Next(5),
                "motion.activity" => random.Next(1001),
                "sword.select" => random.Next(1, 4),
                "sword.depth" => random.Next(8),
                _ => random.Next(2)
            };
            try
            {
                inputs.Apply(new InputCommand(action, value));
            }
            catch (ArgumentException)
            {
                // Not possible in this state, such as pushing in nothing.
            }
            int ticks = random.Next(1, 20000);
            for (int tick = 0; tick < ticks; tick++)
            {
                bool rests = machine.SampleInputs is null || machine.InputsRestUntil > machine.Cycles + SampleTicks;
                ushort[] before = [.. machine.Buttons];
                ushort touched = machine.CapacitiveTouchMask;
                machine.Advance(SampleTicks);
                bool changed = !machine.Buttons.AsSpan().SequenceEqual(before) || machine.CapacitiveTouchMask != touched;
                Assert.False(rests && changed, $"{action} {value}, tick {tick}");
                changes += changed ? 1 : 0;
                resting += rests ? 1 : 0;
            }
        }
        Assert.True(changes > 5, $"{changes} changes");
        Assert.True(resting > 1_000_000, $"{resting} resting ticks");
    }

    [Fact]
    public void ABarcodeKeepsItsLevelUntilTheReportedTime()
    {
        var machine = new PinsMachine();
        var inputs = new DeviceInputs(machine, TestMachine.Controls("behero"));
        Assert.True(inputs.TrySwipeBarcode(1));
        int changes = 0;
        for (ulong time = 0; machine.SampleInputs is { } sample; time += 2000)
        {
            bool rests = machine.InputsRestUntil > time;
            ushort[] before = [.. machine.Buttons];
            sample(time);
            bool changed = !machine.Buttons.AsSpan().SequenceEqual(before);
            Assert.False(rests && changed);
            changes += changed ? 1 : 0;
        }
        Assert.True(changes > 20, $"{changes} changes");
    }
}
