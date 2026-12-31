// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>Reads the receiver's pin as the firmware does: marks and gaps, thirteen bits, three equal words.</summary>
public sealed class WirelessInputTests
{
    private const ulong TicksPerSecond = 96_000_000;
    private const ulong Tick = TicksPerSecond / 48000;
    private const int Swing = 0x010;
    private const int Yellow = 0x080;
    private const int Racket = 0x040;

    private readonly PinsMachine _pins = new();
    private readonly DeviceInputs _inputs;
    private readonly List<int> _bits = [];
    private bool _mark;
    // Long before the first word.
    private ulong _changed;
    private ulong _time = TicksPerSecond;

    public WirelessInputTests()
    {
        HandheldControls controls = TestMachine.Controls("3-in-1-smart-sports");
        _pins.Buttons[1] = 0x100;
        _inputs = new DeviceInputs(_pins, controls);
    }

    private List<int> Receive(double seconds)
    {
        var words = new List<int>();
        for (ulong end = _time + (ulong)(seconds * TicksPerSecond); _time < end; _time += Tick)
        {
            _pins.SampleInputs?.Invoke(_time);
            bool now = (_pins.Buttons[1] & 0x100) == 0;
            if (now == _mark)
            {
                continue;
            }
            double units = (_time - _changed) / 2686.0;
            if (_mark)
            {
                Assert.InRange(units, 8, 14);
            }
            else if (units > 100)
            {
                _bits.Clear();
            }
            else
            {
                Assert.True(units is (>= 9 and <= 13) or (>= 17 and <= 27), $"A gap of {units} units.");
                _bits.Add(units < 14 ? 1 : 0);
            }
            if (_bits.Count == 13)
            {
                int code = _bits.Aggregate(0, (value, bit) => (value << 1) | bit);
                int word = ~(code >> 3) & 0x3ff;
                Assert.Equal(int.PopCount(word) & 7, code & 7);
                words.Add(word);
                _bits.Clear();
            }
            _mark = now;
            _changed = _time;
        }
        return words;
    }

    [Fact]
    public void AHeldKeyRepeatsAndItsReleaseIsSent()
    {
        Assert.Null(_pins.SampleInputs);
        _inputs.SetButton(0, true);
        List<int> held = Receive(0.5);
        Assert.InRange(held.Count, 29, 31);
        Assert.All(held, word => Assert.Equal(Swing, word));

        _inputs.SetButton(0, false);
        List<int> released = Receive(0.5);
        Assert.Equal(0, released[^1]);
        Assert.InRange(released.Count(word => word == 0), 3, 5);
        Assert.Null(_pins.SampleInputs);
        Assert.Equal(0x100, _pins.Buttons[1] & 0x100);
    }

    [Fact]
    public void ShortTapsAreEachSentOftenEnoughToCount()
    {
        _inputs.SetButton(0, true);
        _inputs.SetButton(0, false);
        List<int> words = Receive(0.03);
        _inputs.SetButton(1, true);
        _inputs.SetButton(1, false);
        words.AddRange(Receive(1));
        Assert.InRange(words.Count(word => word == Swing), 3, 5);
        Assert.InRange(words.Count(word => word == Yellow), 3, 5);
        Assert.True(words.LastIndexOf(Swing) < words.IndexOf(Yellow));
        Assert.Equal(0, words[^1]);
    }

    /// <summary>Each press and each release between two arrives as three equal words, however fast they follow.</summary>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(0.033, 2)]
    [InlineData(0.05, 3)]
    [InlineData(0.08, 4)]
    public void FastTapsOfOneKeyStayApart(double pause, int taps)
    {
        var words = new List<int>();
        for (int tap = 0; tap < taps; tap++)
        {
            _inputs.SetButton(0, true);
            words.AddRange(Receive(pause / 2));
            _inputs.SetButton(0, false);
            words.AddRange(Receive(pause / 2));
        }
        words.AddRange(Receive(1));

        var runs = new List<(int Word, int Count)>();
        foreach (int word in words)
        {
            if (runs.Count == 0 || runs[^1].Word != word)
            {
                runs.Add((word, 0));
            }
            runs[^1] = (word, runs[^1].Count + 1);
        }
        Assert.Equal(Enumerable.Range(0, 2 * taps).Select(run => run % 2 == 0 ? Swing : 0), runs.Select(run => run.Word));
        Assert.All(runs, run => Assert.True(run.Count >= 3));
    }

    [Fact]
    public void AStormOfTapsEndsSoonAndWithTheKeyAsItIs()
    {
        for (int tap = 0; tap < 50; tap++)
        {
            _inputs.SetButton(0, true);
            _inputs.SetButton(0, false);
        }
        _inputs.SetButton(0, true);
        _ = Receive(0.3);
        Assert.All(Receive(0.2), word => Assert.Equal(Swing, word));
    }

    [Fact]
    public void KeysPressedTogetherWaitForEachOtherOnlyOnce()
    {
        _inputs.SetDirection(0, true);
        _inputs.SetButton(0, true);
        _inputs.SetButton(1, true);
        Assert.Equal([0x004 | Swing | Yellow], Receive(0.2).Distinct());
    }

    [Fact]
    public void AResetFallsSilentAtOnce()
    {
        _inputs.SetButton(0, true);
        _ = Receive(0.105);
        _inputs.ResetHostModels();
        Assert.Null(_pins.SampleInputs);
        Assert.Equal(0x100, _pins.Buttons[1] & 0x100);
        Assert.Empty(Receive(0.2));
    }

    [Fact]
    public void ThePieceIsSentWhenAttachedAndWithEveryKey()
    {
        _inputs.SelectAccessory(2);
        Assert.All(Receive(0.5), word => Assert.Equal(Racket, word));
        Assert.Null(_pins.SampleInputs);

        _inputs.SetDirection(0, true);
        Assert.All(Receive(0.2), word => Assert.Equal(Racket | 0x004, word));
        _inputs.Release();
        Assert.Equal(Racket, Receive(0.2)[^1]);
        Assert.Null(_pins.SampleInputs);
        _inputs.SetButton(0, true);
        Assert.All(Receive(0.2), word => Assert.Equal(Racket | Swing, word));
    }

    [Fact]
    public void ASnapshotContinuesTheWordUnderWay()
    {
        _inputs.SetButton(0, true);
        _ = Receive(0.105);
        var copy = new PinsMachine();
        copy.Buttons[1] = _pins.Buttons[1];
        _ = _inputs.Capture().Resume(copy);
        for (ulong end = _time + (TicksPerSecond / 5); _time < end; _time += Tick)
        {
            _pins.SampleInputs?.Invoke(_time);
            copy.SampleInputs?.Invoke(_time);
            Assert.Equal(_pins.Buttons[1], copy.Buttons[1]);
            Assert.Equal(_pins.InputsRestUntil, copy.InputsRestUntil);
        }
    }

    /// <summary>The pin never changes at a tick before the time the inputs said they rest until.</summary>
    [Fact]
    public void TheHandleTellsWhenItNextChangesThePin()
    {
        _inputs.SetButton(2, true);
        for (int tick = 0; tick < 5000; tick++)
        {
            ushort before = _pins.Buttons[1];
            ulong rest = _pins.InputsRestUntil;
            _pins.SampleInputs?.Invoke(_time);
            Assert.True(before == _pins.Buttons[1] || _time >= rest);
            _time += Tick;
        }
    }

    [Theory]
    [InlineData("\"wirelessHandle\":{\"receiver\":{\"port\":\"B\",\"bit\":8,\"activeLow\":true}},", "10")]
    [InlineData("\"wirelessHandle\":{\"receiver\":{\"type\":\"powerKey\"}},", "4")]
    [InlineData("\"wirelessHandle\":{},", "4")]
    [InlineData("", "4")]
    [InlineData("\"selector\":{\"name\":\"Piece\",\"pins\":null,\"choices\":[]},", "4")]
    [InlineData("\"wirelessHandle\":{\"receiver\":null},", "4")]
    [InlineData("\"footMat\":{\"pads\":null,\"home\":null},", "4")]
    public void AKeyNeedsAHandleAndABitOfItsWord(string handle, string bit)
    {
        string board = $$"""
            {
              "id":"handle","name":"Handle","isDefault":true,"cartridge":"rom",{{handle}}
              "buttons":{"A":[{"type":"wireless","bit":{{bit}}}]}
            }
            """;
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([("gpl162xx/handle.json", board)]));
    }

    [Fact]
    public void TheHandleWorksOnARealBoard()
    {
        HandheldControls controls = TestMachine.Controls("3-in-1-smart-sports");
        Gpl162xx chip = TestMachine.CreateGpl162xx(controls);
        var inputs = new DeviceInputs(chip, controls);
        inputs.SetButton(0, true);
        int changes = 0;
        ushort last = chip.Buttons[1];
        for (ulong end = chip.Cycles + 1_500_000; chip.Cycles < end;)
        {
            chip.StepInstruction();
            changes += chip.Buttons[1] != last ? 1 : 0;
            last = chip.Buttons[1];
        }
        Assert.Equal(28, changes);
    }
}
