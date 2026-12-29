// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class PwmOutputTests
{
    [Fact]
    public void ConfiguringATimerAsPwmReportsItsSquareWave()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        var reports = new List<PwmOutput>();
        machine.PwmOutputChanged = reports.Add;

        // Timer B as a carrier: system clock / 2, PWM mode, 1847 counts, 50% duty.
        machine.Bus.Write(0x7a08, 0x0060);
        machine.Bus.Write(0x7a09, 0xc000);
        machine.Bus.Write(0x7a0a, 0xf8c9);
        machine.Bus.Write(0x7a0b, 0x8000 + (0x737 / 2) - 1);
        machine.Bus.Write(0x7a08, 0x2060);

        PwmOutput output = reports[^1];
        Assert.Equal(1, output.Timer);
        Assert.True(output.Enabled);
        Assert.Equal(24_000_000UL, output.CountHz);
        Assert.Equal(0x737u, output.Period);
        Assert.Equal(24_000_000.0 / 0x737, output.FrequencyHz);
        Assert.All(reports.Take(reports.Count - 1), report => Assert.False(report.Enabled));

        machine.Bus.Write(0x7a09, 0x0000);
        Assert.False(reports[^1].Enabled);
        Assert.Equal(0, reports[^1].FrequencyHz);
    }
}
