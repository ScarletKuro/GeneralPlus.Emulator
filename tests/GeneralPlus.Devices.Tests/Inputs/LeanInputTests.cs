// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>A device that is leaned in front of the player, with a touch channel for a button and covers.</summary>
public sealed class LeanInputTests
{
    private readonly Gpl951xx _machine = TestMachine.Create("sumikko-friend");
    private readonly DeviceInputs _inputs;
    private readonly MotionSensor _sensor;

    public LeanInputTests()
    {
        _inputs = new DeviceInputs(_machine, TestMachine.Controls("sumikko-friend"));
        MotionSensor? sensor = _machine.MotionSensor;
        Assert.NotNull(sensor);
        _sensor = sensor;
        _sensor.WriteRegister(0x20, 0x47);
        _sensor.WriteRegister(0x23, 0x88);
    }

    // The sensor's X points to the right, its Y down and its Z into the back; held at rest,
    // the top leans 30 degrees away from the player.
    [Theory]
    [InlineData(-1, 0, -866, -500)]
    [InlineData(0, 707, -612, -354)]
    [InlineData(1, -707, -612, -354)]
    [InlineData(2, 0, 0, -1000)]
    [InlineData(3, 0, -966, 259)]
    public void ADirectionLeansTheDevice(int direction, int x, int y, int z)
    {
        if (direction >= 0)
        {
            _inputs.SetDirection(direction, true);
        }
        Run(frames: 30);
        Assert.Equal((x, y, z), Acceleration());
        // Held still, nothing interrupts compiled code.
        Assert.Null(_machine.SampleInputs);
        if (direction >= 0)
        {
            _inputs.SetDirection(direction, false);
            Run(frames: 30);
            Assert.Equal((0, -866, -500), Acceleration());
        }
    }

    [Fact]
    public void TurnedOverTheTopPointsDown()
    {
        _inputs.Flip(true);
        Run(frames: 60);
        // The screen still faces the player, so only the top has changed ends.
        Assert.Equal((0, 866, -500), Acceleration());
        _inputs.Apply(new InputCommand("release"));
        Run(frames: 5);
        Assert.Equal((0, 866, -500), Acceleration());
        _inputs.Flip(false);
        Run(frames: 60);
        Assert.Equal((0, -866, -500), Acceleration());
    }

    // The player's right is the device's left once it is upside down.
    [Theory]
    [InlineData(0, -707)]
    [InlineData(1, 707)]
    public void TurnedOverItStillLeansTheWayThePlayerSees(int direction, int x)
    {
        _inputs.Flip(true);
        _inputs.SetDirection(direction, true);
        Run(frames: 60);
        Assert.Equal((x, 612, -354), Acceleration());
    }

    // Port B 1 and 3 are the left and right buttons, 2 cancels; all pull their pin low.
    [Fact]
    public void TurnedOverTheNamedButtonsChangePlaces()
    {
        Gpl951xx machine = TestMachine.Create("sumikko-dx");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("sumikko-dx"));
        Assert.Equal(1 << 1, Pressed(0));
        Assert.Equal(1 << 2, Pressed(3));
        inputs.Flip(true);
        Assert.Equal(1 << 3, Pressed(0));
        Assert.Equal(1 << 1, Pressed(2));
        Assert.Equal(1 << 2, Pressed(3));

        int Pressed(int button)
        {
            int released = machine.Buttons[1];
            inputs.SetButton(button, true);
            int changed = released ^ machine.Buttons[1];
            inputs.SetButton(button, false);
            return changed;
        }
    }

    [Fact]
    public void AShakeSwingsSmoothlyAlongTheDevice()
    {
        Run(frames: 30);
        _inputs.Gesture(MotionGesture.Shake);
        int lowest = 0;
        int highest = -2000;
        for (int frame = 0; frame < 30; frame++)
        {
            Run(frames: 1);
            (int x, int y, int z) = Acceleration();
            Assert.Equal((0, -500), (x, z));
            lowest = Math.Min(lowest, y);
            highest = Math.Max(highest, y);
        }
        Assert.True(lowest < -1800 && highest > 200, $"{lowest} to {highest}");
        Run(frames: 30);
        Assert.Equal((0, -866, -500), Acceleration());
        Assert.Throws<ArgumentException>(() => _inputs.Apply(new InputCommand("motion.throw")));
    }

    [Fact]
    public void AButtonCanBeATouchChannel()
    {
        _inputs.SetButton(2, true);
        Assert.Equal(1 << 10, _machine.CapacitiveTouchMask);
        _inputs.SetButton(2, false);
        Assert.Equal(0, _machine.CapacitiveTouchMask);
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("\"-y\"", "\"y\"", false)]
    [InlineData("\"-y\"", "\"x\"", false)]
    [InlineData("\"-y\"", "\"w\"", false)]
    [InlineData("\"restDegrees\": 30", "\"restDegrees\": 61", false)]
    [InlineData("\"right\": \"x\", \"top\": \"-y\"", "\"right\": \"-y\", \"top\": \"x\"", false)]
    [InlineData("\"right\": \"x\", \"top\": \"-y\", \"front\": \"-z\"", "\"right\": \"-y\", \"top\": \"x\", \"front\": \"z\"", true)]
    [InlineData("\"restDegrees\": 30", "\"restDegrees\": 30, \"swap\": [\"A\", \"B\"]", true)]
    [InlineData("\"restDegrees\": 30", "\"restDegrees\": 30, \"swap\": [\"A\", \"A\"]", false)]
    [InlineData("\"restDegrees\": 30", "\"restDegrees\": 30, \"swap\": [\"A\"]", false)]
    [InlineData("\"restDegrees\": 30", "\"restDegrees\": 30, \"swap\": [\"A\", \"D\"]", false)]
    [InlineData("\"bit\": 10", "\"bit\": 16", false)]
    [InlineData("\"bit\": 10", "\"bit\": 10, \"port\": \"B\"", false)]
    [InlineData("\"shape\": \"cover\"", "\"shape\": \"hat\"", false)]
    public void TheProfileDescribesABoardThatCanExist(string part, string replacement, bool valid)
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "profiles", "gpl951xx", "sumikko-friend.json"))
            .Replace("\"id\": \"sumikko-friend\"", "\"id\": \"sumikko-friend\", \"isDefault\": true");
        if (part.Length > 0)
        {
            Assert.Contains(part, json);
            json = json.Replace(part, replacement);
        }
        Exception? error = Record.Exception(() => DeviceProfileCatalog.Load([("gpl951xx/sumikko-friend.json", json)]));
        Assert.Equal(valid, error is null);
        Assert.True(valid || error is InvalidDataException);
    }

    private void Run(int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            _machine.RunFrame();
        }
    }

    private (int X, int Y, int Z) Acceleration() => (Sample(0), Sample(1), Sample(2));

    private int Sample(int axis)
    {
        byte register = (byte)(0x28 + (axis * 2));
        return (short)(_sensor.ReadRegister(register) | (_sensor.ReadRegister((byte)(register + 1)) << 8)) >> 4;
    }
}
