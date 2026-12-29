// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>A controller shaped like a sword: it is swung, spun and leaned to aim, and its directions are buttons.</summary>
public sealed class SwungSwordTests
{
    private const string Profile = "power-rangers-force-in-time";
    private const uint PortAData = 0x7860;
    private const int Left = 0;
    private const int Right = 1;
    // One g in the sensor's power-on range, which ends at two.
    private const int Gravity = 128;

    private readonly Gpl162xx _machine;
    private readonly DeviceInputs _inputs;
    private readonly MotionSensor _sensor;

    public SwungSwordTests()
    {
        HandheldControls controls = TestMachine.Controls(Profile);
        _machine = TestMachine.CreateGpl162xx(controls);
        _inputs = new DeviceInputs(_machine, controls);
        MotionSensor? sensor = _machine.MotionSensor;
        Assert.NotNull(sensor);
        _sensor = sensor;
    }

    /// <summary>The blade is drawn back, swept to its side and stopped there, all within a quarter of a second.</summary>
    [Theory]
    [InlineData(0, -1, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(3, 0, -1)]
    public void ASwingIsDrawnBackSweptAndStopped(int side, int x, int z)
    {
        Run(2);
        Assert.Equal((0, Gravity, 0), Acceleration());
        _inputs.Apply(new InputCommand(InputActions.MotionSwing, side));

        var strokes = new List<int>();
        for (int frame = 0; frame < 20; frame++)
        {
            Run(1);
            (int X, int Y, int Z) now = Acceleration();
            Assert.Equal(Gravity, now.Y);
            Assert.Equal(0, x == 0 ? now.X : now.Z);
            int along = Math.Sign((now.X * x) + (now.Z * z));
            if (strokes.Count == 0 || strokes[^1] != along)
            {
                strokes.Add(along);
            }
        }
        Assert.Equal([-1, 1, -1, 0], strokes);
    }

    [Fact]
    public void ASpinGoesRoundUntilItIsLetGo()
    {
        _inputs.Apply(new InputCommand(InputActions.MotionHold));
        var quarters = new HashSet<(int, int)>();
        for (int frame = 0; frame < 120; frame++)
        {
            Run(1);
            (int x, int y, int z) = Acceleration();
            Assert.Equal(Gravity, y);
            quarters.Add((Math.Sign(x), Math.Sign(z)));
        }
        Assert.Superset(new HashSet<(int, int)> { (1, 1), (1, -1), (-1, 1), (-1, -1) }, quarters);

        _inputs.Apply(new InputCommand(InputActions.MotionHold, 0));
        Run(2);
        Assert.Equal((0, Gravity, 0), Acceleration());
    }

    /// <summary>The sight stays where it is while neither direction is held, and the sword straightens after the shot.</summary>
    [Fact]
    public void HoldingTheAimButtonLeansTheSwordAndKeepsItThere()
    {
        _inputs.Apply(new InputCommand("button.B"));
        _inputs.SetDirection(Left, true);
        Run(12);
        _inputs.SetDirection(Left, false);
        Run(2);
        (int X, int Y, int Z) aimed = Acceleration();
        // Leaned to the left, the sensor's right side points up.
        Assert.True(aimed.X > 0, $"{aimed}");
        Run(30);
        Assert.Equal(aimed, Acceleration());

        _inputs.SetDirection(Right, true);
        Run(90);
        Assert.True(Acceleration().X < 0, $"{Acceleration()}");
        _inputs.SetDirection(Right, false);
        _inputs.Apply(new InputCommand("button.B", 0));
        Run(60);
        Assert.Equal((0, Gravity, 0), Acceleration());
    }

    [Theory]
    [InlineData(Left, 10)]
    [InlineData(Right, 11)]
    [InlineData(2, 8)]
    [InlineData(3, 9)]
    public void WithoutAimingADirectionIsOnlyAButton(int direction, int bit)
    {
        Run(1);
        ushort released = _machine.Read(PortAData);
        _inputs.SetDirection(direction, true);
        Assert.Equal(1 << bit, released ^ _machine.Read(PortAData));
        Run(30);
        Assert.Equal((0, Gravity, 0), Acceleration());
    }

    [Fact]
    public void OnlyASwordIsSwungAndNothingElseIsDoneWithIt()
    {
        Assert.False(_inputs.TryApply(new InputCommand(InputActions.MotionSwing, 4)));
        Assert.False(_inputs.TryApply(new InputCommand(InputActions.MotionThrow)));
        HandheldControls wheel = TestMachine.Controls("bikini-bottom-500");
        Assert.False(new DeviceInputs(TestMachine.CreateGpl162xx(wheel), wheel).TryApply(new InputCommand(InputActions.MotionSwing)));
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("\"aimButton\": \"B\"", "\"aimButton\": \"D\"", false)]
    [InlineData("\"aimButton\": \"B\"", "\"aimButton\": \"B\", \"restDegrees\": 10", false)]
    [InlineData("\"aimButton\": \"B\"", "\"aimButton\": \"B\", \"wheelDegrees\": 65", false)]
    [InlineData("\"aimButton\": \"B\"", "\"aimButton\": \"B\", \"swap\": [\"A\", \"B\"]", false)]
    [InlineData(", \"aimButton\": \"B\"", "", false)]
    public void TheProfileDescribesASwordThatCanExist(string part, string replacement, bool valid)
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
