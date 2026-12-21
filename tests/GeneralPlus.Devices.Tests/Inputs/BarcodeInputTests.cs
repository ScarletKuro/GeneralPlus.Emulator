// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class BarcodeInputTests
{
    private const string Board = """
        {
          "id":"reader","name":"Reader","isDefault":true,"cartridge":"nand",
          "portDefaults":{"A":0,"B":256},
          "eeprom":{"clock":3,"data":4},
          "buttons":{"A":[{"port":"A","bit":12,"activeLow":true}]},
          "barcodeReader":{
            "signal":{"port":"B","bit":8,"activeLow":true},
            "fields":[FIELDS]
          }
        }
        """;

    private static BarcodeReaderProfile Reader(string fields)
    {
        BarcodeReaderProfile? reader = DeviceProfileCatalog
            .Load([("gpl162xx/reader.json", Board.Replace("FIELDS", fields, StringComparison.Ordinal))]).Fallback.BarcodeReader;
        Assert.NotNull(reader);
        return reader;
    }

    /// <summary>Records the bar widths of a swipe, in modules, as the pin shows them.</summary>
    private static List<int> Swipe(BarcodeReaderProfile reader, int number)
    {
        const ulong ticksPerSecond = 96_000_000;
        const ulong tick = ticksPerSecond / 48000;
        const ulong module = ticksPerSecond / 1000;
        var pins = new PinsMachine();
        pins.Buttons[1] = 0x100;
        var input = new BarcodeInput(reader);
        input.Swipe(number);
        var widths = new List<int>();
        bool dark = false;
        ulong changed = 0;
        for (ulong time = 0; input.Moving; time += tick)
        {
            input.Sample(pins, ticksPerSecond, time);
            bool now = (pins.Buttons[1] & 0x100) == 0;
            if (now != dark)
            {
                widths.Add((int)((time - changed + module / 2) / module));
                changed = time;
                dark = now;
            }
        }
        Assert.False(dark, "The card leaves the reader light.");
        return widths;
    }

    [Theory]
    [InlineData(1, "000011")]
    [InlineData(864, "008648")]
    [InlineData(9999, "099996")]
    public void SwipePrintsTheNumberWithItsCheckDigit(int number, string digits)
    {
        // EAN "L" digit patterns: light, dark, light, dark.
        string[] patterns = ["3211", "2221", "2122", "1411", "1132", "1231", "1114", "1312", "1213", "3112"];
        List<int> widths = Swipe(Reader("""{"name":"Card","options":["1"]}"""), number);

        // A light margin, then the start guard. The last digit ends in a dark bar.
        Assert.Equal(1 + 3 + 6 * 4, widths.Count);
        Assert.True(widths[0] >= 10);
        Assert.Equal([1, 1, 1], widths.Skip(1).Take(3));
        string read = string.Concat(widths.Skip(4).Chunk(4).Select(bars => Array.IndexOf(patterns, string.Concat(bars))));
        Assert.Equal(digits, read);
    }

    [Fact]
    public void RotatedFieldStartsOneOptionLaterForEachOptionOfItsRotor()
    {
        BarcodeReaderProfile reader = Reader("""
            {"name":"Item","options":["a","b","c"],"step":3},
            {"name":"Age","options":["x","y","z"],"rotatedBy":"Item"}
            """);
        Assert.Equal(9, reader.CardCount);
        Assert.Equal([1, 2, 3], Enumerable.Range(0, 3).Select(age => reader.CardNumber([0, age])));
        Assert.Equal([6, 4, 5], Enumerable.Range(0, 3).Select(age => reader.CardNumber([1, age])));
        Assert.Equal([8, 9, 7], Enumerable.Range(0, 3).Select(age => reader.CardNumber([2, age])));
    }

    [Theory]
    [InlineData("""{"name":"A","options":["1","2"]},{"name":"B","options":["1","2"]}""")]
    [InlineData("""{"name":"A","options":["1","2"],"step":3}""")]
    [InlineData("""{"name":"A","options":["1","2"],"rotatedBy":"A"}""")]
    [InlineData("""{"name":"A","options":["1"]},{"name":"A","options":["1"]}""")]
    [InlineData("""{"name":"A","options":[]}""")]
    public void FieldsThatDoNotNameEveryCardOnceAreRejected(string fields)
    {
        Assert.Throws<InvalidDataException>(() => Reader(fields));
    }

    [Fact]
    public void ActionSwipesOneCardAtATimeAndStopsSamplingAfterwards()
    {
        var machine = new PinsMachine();
        machine.Buttons[1] = 0x100;
        HandheldControls controls = DeviceProfileCatalog.Load([("gpl162xx/reader.json",
            Board.Replace("FIELDS", """{"name":"Card","options":["1","2"]}""", StringComparison.Ordinal))]).Fallback;
        var inputs = new DeviceInputs(machine, controls);
        var applied = new List<InputCommand>();
        inputs.Applied += applied.Add;
        Assert.Null(machine.SampleInputs);

        inputs.Apply(new InputCommand(InputActions.BarcodeSwipe, 2));
        Assert.False(inputs.TrySwipeBarcode(1));
        Assert.Equal([new InputCommand(InputActions.BarcodeSwipe, 2)], applied);
        Assert.NotNull(machine.SampleInputs);
        for (ulong time = 0; machine.SampleInputs is { } sample; time += 2000)
        {
            Assert.True(time < machine.CyclesPerSecond, "A swipe takes well under a second.");
            sample(time);
        }
        Assert.True(inputs.TrySwipeBarcode(1));
        inputs.Release();
        Assert.Null(machine.SampleInputs);
        Assert.Equal(0x100, machine.Buttons[1] & 0x100);
        Assert.ThrowsAny<Exception>(() => inputs.Apply(new InputCommand(InputActions.BarcodeSwipe, 3)));
    }
}
