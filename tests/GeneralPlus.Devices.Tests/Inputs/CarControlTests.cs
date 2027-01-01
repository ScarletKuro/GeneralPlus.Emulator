// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>A dashboard whose steering wheel and gear lever only close contacts.</summary>
public sealed class CarControlTests
{
    private const string Profile = "boku-wa-tomica-driver";
    private const int Port = 2;
    private const int Brake = 1 << 6;
    private const int Fast = 1 << 7;
    private const int Left = 1 << 8;
    private const int Right = 1 << 9;

    private readonly HandheldControls _controls = TestMachine.Controls(Profile);
    private readonly Gpl162xx _machine;
    private readonly DeviceInputs _inputs;

    public CarControlTests()
    {
        _machine = TestMachine.CreateGpl162xx(_controls);
        _inputs = new DeviceInputs(_machine, _controls);
    }

    private int Closed => ~_machine.ReadPins(Port) & (Brake | Fast | Left | Right);

    [Fact]
    public void TheGearLeverStaysInItsNotchAndStartsInTheOneWithoutAContact()
    {
        Assert.Equal((1, 0), (_controls.StartGear, Closed));
        _inputs.Apply(new InputCommand(InputActions.Gear, 0));
        Assert.Equal(Fast, Closed);
        _inputs.Release();
        Assert.Equal(Fast, Closed);
        _inputs.SetGear(2);
        Assert.Equal(Brake, Closed);
        Assert.Throws<ArgumentException>(() => _inputs.SetGear(3));
        Assert.Throws<ArgumentException>(() => _inputs.SetGear(-1));
        _inputs.ResetHostModels();
        Assert.Equal(0, Closed);
    }

    /// <summary>A small turn closes nothing; a far one stays closed until the wheel is nearly straight.</summary>
    [Fact]
    public void AWheelWithoutASensorClosesAContactWhenItIsTurnedFar()
    {
        Assert.True(_controls.Steered);
        Assert.False(_controls.WheelPulls);
        _inputs.SetTilt(40);
        Assert.Equal(0, Closed);
        _inputs.SetTilt(100);
        Assert.Equal(Right, Closed);
        _inputs.SetTilt(50);
        Assert.Equal(Right, Closed);
        _inputs.SetTilt(-100);
        Assert.Equal(Left, Closed);
        _inputs.SetTilt(0);
        Assert.Equal(0, Closed);
        _inputs.SetDirection(0, true);
        Assert.Equal(Left, Closed);
        Assert.Throws<ArgumentException>(() => _inputs.Gesture(MotionGesture.Shake));
    }

    /// <summary>Nothing would send a turn of the wheel through a wireless handle.</summary>
    [Theory]
    [InlineData(Profile, "\"port\": \"C\", \"bit\": 9, \"activeLow\": true")]
    [InlineData("bikini-bottom-500", "\"port\": \"A\", \"bit\": 11, \"activeLow\": true")]
    public void AWheelDoesNotTurnThroughAWirelessHandle(string id, string contact)
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "profiles", "gpl162xx", $"{id}.json"))
            .Replace($"\"id\": \"{id}\"", $"\"id\": \"{id}\", \"isDefault\": true, \"wirelessHandle\": {{ \"receiver\": {{ \"port\": \"B\", \"bit\": 15, \"activeLow\": true }} }}");
        Assert.Contains(contact, json);
        DeviceProfileCatalog.Load([($"gpl162xx/{id}.json", json)]);

        string wireless = json.Replace(contact, "\"type\": \"wireless\", \"bit\": 1");
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([($"gpl162xx/{id}.json", wireless)]));
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("\"steeringWheel\": true,", "", false)]
    [InlineData("\"right\": [", "\"up\": [", false)]
    [InlineData("{ \"name\": \"D1\" },", "", false)]
    [InlineData("{ \"name\": \"D1\" }", "{ \"name\": \"\" }", false)]
    [InlineData("{ \"name\": \"D1\" }", "{ \"name\": \"D1\", \"signals\": [{ \"port\": \"C\", \"bit\": 1 }] }", false)]
    [InlineData("\"port\": \"C\", \"bit\": 7", "\"port\": \"C\", \"bit\": 11", false)]
    [InlineData("{ \"port\": \"C\", \"bit\": 7, \"activeLow\": true }", "null", false)]
    [InlineData("{ \"port\": \"C\", \"bit\": 7, \"activeLow\": true }", "{}", false)]
    [InlineData("\"port\": \"C\", \"bit\": 7", "\"port\": \"C\", \"bit\": 16", false)]
    [InlineData("\"bit\": 7, \"activeLow\": true", "\"bit\": 7", false)]
    [InlineData("\"factoryContents\": \"07", "\"factoryContents\": \"0", false)]
    [InlineData("\"factoryContents\": \"07", "\"factoryContents\": \"0g", false)]
    [InlineData("\"size\": 256", "\"size\": 128", false)]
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
}
