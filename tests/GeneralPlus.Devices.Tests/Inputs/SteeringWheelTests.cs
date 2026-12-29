// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>A controller shaped like a steering wheel: the directions press its arrow buttons and turn it.</summary>
public sealed class SteeringWheelTests
{
    private const string Profile = "bikini-bottom-500";
    private const uint PortAData = 0x7860;
    private const int Left = 0;
    private const int Right = 1;
    private const int Up = 2;
    private const int Down = 3;
    // One g in the sensor's power-on range, and what 65 degrees leave of it in the direction of the turn.
    private const int Gravity = 128;
    private const int Turned = 115;

    private readonly Gpl162xx _machine;
    private readonly DeviceInputs _inputs;
    private readonly MotionSensor _sensor;

    public SteeringWheelTests()
    {
        HandheldControls controls = TestMachine.Controls(Profile);
        _machine = TestMachine.CreateGpl162xx(controls);
        _inputs = new DeviceInputs(_machine, controls);
        MotionSensor? sensor = _machine.MotionSensor;
        Assert.NotNull(sensor);
        _sensor = sensor;
    }

    [Theory]
    [InlineData(Left, Turned, 10)]
    [InlineData(Right, -Turned, 11)]
    public void ADirectionTurnsTheWheelAndPressesItsButton(int direction, int sideways, int bit)
    {
        Run(frames: 30);
        (int x, int y, int z) rest = Acceleration();
        Assert.Equal((0, 90, 90), rest);
        ushort released = _machine.Read(PortAData);

        _inputs.SetDirection(direction, true);
        Assert.Equal(1 << bit, released ^ _machine.Read(PortAData));
        Run(frames: 30);
        Assert.Equal(sideways, Acceleration().X);

        _inputs.SetDirection(direction, false);
        Assert.Equal(released, _machine.Read(PortAData));
        Run(frames: 30);
        Assert.Equal(rest, Acceleration());
    }

    /// <summary>Dragged, the wheel turns as far as the hand does, and only a far turn presses the arrow button.</summary>
    [Fact]
    public void TheWheelTurnsAsFarAsItIsDragged()
    {
        Run(frames: 30);
        ushort released = _machine.Read(PortAData);
        _inputs.SetTilt(40);
        Run(frames: 30);
        Assert.InRange(Acceleration().X, -Gravity * 47 / 100, -Gravity * 41 / 100);
        Assert.Equal(released, _machine.Read(PortAData));

        _inputs.SetTilt(100);
        Assert.Equal(1 << 11, released ^ _machine.Read(PortAData));
        _inputs.SetTilt(50);
        Assert.Equal(1 << 11, released ^ _machine.Read(PortAData));
        Run(frames: 30);
        Assert.InRange(Acceleration().X, -Turned + 1, -1);

        // A key turns it all the way, and the hand still has it afterwards.
        _inputs.SetDirection(Left, true);
        Run(frames: 30);
        Assert.Equal(Turned, Acceleration().X);
        _inputs.SetDirection(Left, false);
        Assert.Equal(1 << 11, released ^ _machine.Read(PortAData));

        _inputs.SetTilt(0);
        Run(frames: 30);
        Assert.Equal((0, 90, 90), Acceleration());
        Assert.Equal(released, _machine.Read(PortAData));
    }

    /// <summary>The far turn takes no longer than leaning a device does.</summary>
    [Fact]
    public void TheWheelReachesItsTurnWithinTenFrames()
    {
        Run(frames: 5);
        _inputs.SetDirection(Left, true);
        Run(frames: 4);
        Assert.InRange(Acceleration().X, 20, Turned - 1);
        Run(frames: 6);
        Assert.Equal(Turned, Acceleration().X);
    }

    [Theory]
    [InlineData(Up)]
    [InlineData(Down)]
    public void AWheelIsNotLaidFlatOrTurnedOver(int direction)
    {
        Run(frames: 30);
        (int, int, int) rest = Acceleration();
        ushort released = _machine.Read(PortAData);
        _inputs.SetDirection(direction, true);
        Run(frames: 30);
        Assert.Equal(rest, Acceleration());
        Assert.Equal(released, _machine.Read(PortAData));
        Assert.Throws<ArgumentException>(() => _inputs.Flip(true));
        Assert.False(TestMachine.Controls(Profile).TurnsOver);
    }

    [Fact]
    public void AJerkIsFeltAlongTheWheel()
    {
        Run(frames: 30);
        _inputs.Gesture(MotionGesture.Shake);
        int highest = 0;
        for (int frame = 0; frame < 30; frame++)
        {
            Run(frames: 1);
            highest = Math.Max(highest, Acceleration().Y);
        }
        Assert.True(highest > Gravity * 3 / 2, $"{highest}");
    }

    /// <summary>The phone turns as the wheel does, and stays a wheel however far it goes.</summary>
    [Fact]
    public void ThePhoneIsTheWheel()
    {
        const double degree = Math.PI / 180;
        Run(frames: 5);
        Hold(0);
        Assert.InRange(Acceleration().X, -10, 10);
        Hold(65);
        Assert.InRange(Acceleration().X, -Gravity, -Gravity / 2);
        Hold(-65);
        Assert.InRange(Acceleration().X, Gravity / 2, Gravity);
        Hold(180);
        Assert.False(_inputs.TurnedOver);

        void Hold(int side)
        {
            double upright = Math.Cos(45 * degree);
            for (int reading = 0; reading < 120; reading++)
            {
                _inputs.FollowPhone(new PhoneMotion((int)(-1000 * Math.Sin(side * degree)),
                    (int)(1000 * Math.Cos(side * degree) * upright), (int)(1000 * Math.Cos(side * degree) * upright), 0, 0, 0, 16));
            }
            Run(frames: 2);
        }
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("\"wheelDegrees\": 65", "\"wheelDegrees\": 29", false)]
    [InlineData("\"wheelDegrees\": 65", "\"wheelDegrees\": 91", false)]
    [InlineData("\"wheelDegrees\": 65", "\"wheelDegrees\": 65, \"swap\": [\"A\", \"B\"]", false)]
    // Only a wheel has direction buttons beside its sensor, and only for the ways it turns.
    [InlineData(", \"wheelDegrees\": 65", "", false)]
    [InlineData("\"right\": [", "\"up\": [", false)]
    [InlineData("\"port\": \"B\", \"bit\": 3", "\"port\": \"B\", \"bit\": 16", false)]
    [InlineData("\"externalRam\": 8388608", "\"externalRam\": 8388610", false)]
    [InlineData("\"sensor\": \"bma150\"", "\"sensor\": \"lis3dh\", \"address\": 25", false)]
    public void TheProfileDescribesABoardThatCanExist(string part, string replacement, bool valid)
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "profiles", "gpl162xx", $"{Profile}.json"))
            .Replace($"\"id\": \"{Profile}\"", $"\"id\": \"{Profile}\", \"isDefault\": true");
        if (part.Length > 0)
        {
            Assert.Contains(part, json);
            json = json.Replace(part, replacement);
        }
        Exception? error = Record.Exception(() => DeviceProfileCatalog.Load([($"gpl162xx/{Profile}.json", json)]));
        Assert.Equal(valid, error is null);
        Assert.True(valid || error is InvalidDataException, $"{error}");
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
        byte register = (byte)(2 + (axis * 2));
        return (short)(_sensor.ReadRegister(register) | (_sensor.ReadRegister((byte)(register + 1)) << 8)) >> 6;
    }
}
