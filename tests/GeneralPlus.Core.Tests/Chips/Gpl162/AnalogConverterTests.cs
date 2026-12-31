// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class AnalogConverterTests
{
    private const uint Control = 0x7961;
    private const uint Data = 0x7962;
    private const int Finished = 0x8000;
    private const int Ready = 0x0080;
    private const int Start = 0x0040;

    [Fact]
    public void AConversionFinishesUntilTheFlagIsCleared()
    {
        var chip = new Gpl162xx(new byte[1 << 20], CartridgeFormat.Rom);
        Assert.Equal(Ready, chip.Read(Control) & (Finished | Ready | Start));

        chip.Write(Control, Start);
        Assert.Equal(Finished | Ready, chip.Read(Control) & (Finished | Ready | Start));
        Assert.True(chip.Read(Data) > 0x94ff, "A charged battery.");

        chip.Write(Control, 0x0001);
        Assert.Equal(Finished, chip.Read(Control) & Finished);
        chip.Write(Control, Finished);
        Assert.Equal(0, chip.Read(Control) & Finished);
        chip.Write(Control, Finished | Start);
        Assert.Equal(Finished, chip.Read(Control) & Finished);
    }

    [Fact]
    public void EveryConversionReadsTheBatteryALittleDifferently()
    {
        var chip = new Gpl162xx(new byte[1 << 20], CartridgeFormat.Rom);
        var samples = new HashSet<ushort>();
        for (int conversion = 0; conversion < 200; conversion++)
        {
            chip.Cpu.PendingCycles += 5000;
            chip.Write(Control, Finished | Start);
            ushort sample = chip.Read(Data);
            Assert.InRange(sample, 0xc000, 0xc1ff);
            Assert.Equal(0, sample & 0x000f);

            chip.Cpu.PendingCycles += 5000;
            chip.Write(Data, 0);
            chip.Write(Control, 0x0001);
            Assert.Equal(sample, chip.Read(Data));
            samples.Add(sample);
        }
        Assert.InRange(samples.Count, 28, 32);
    }

    [Fact]
    public void ACheckpointKeepsTheSample()
    {
        var chip = new Gpl162xx(new byte[1 << 20], CartridgeFormat.Rom);
        chip.Cpu.PendingCycles = 12_345;
        chip.Write(Control, Start);
        ushort sample = chip.Read(Data);
        Assert.NotEqual(0xc000, sample);

        var restored = new Gpl162xx(new byte[1 << 20], CartridgeFormat.Rom);
        Assert.True(restored.TryRestoreCheckpoint(chip.CreateCheckpoint(), out string? error), error);
        Assert.Equal(sample, restored.Read(Data));
    }

    /// <summary>A release kept no sample; firmware that reads one without starting a conversion must not see an empty battery.</summary>
    [Fact]
    public void ASaveOfAReleaseReadsAFullBattery()
    {
        Gpl162xx chip = DmaInterruptTests.Chip();
        Assert.True(chip.TryRestoreCheckpoint(DmaInterruptTests.ReleasedCheckpoint(), out string? error), error);
        Assert.Equal(0xc000, chip.Read(Data));
    }
}
