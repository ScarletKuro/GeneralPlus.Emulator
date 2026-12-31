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
}
