// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class Gpl951xx
{
    /// <summary>External supply voltage for the internal LDOV50 battery monitor.</summary>
    public int SupplyMillivolts { get; set; } = 3000;

    private ushort ConvertAdc(int channel)
    {
        if (channel < Adc.Length)
        {
            return Adc[channel];
        }

        // Channels 6 and 7 select the 1.2 V bandgap and half the LDOV50
        // supply. The 12-bit result is left aligned in the data register.
        int reference = 1500 + ((_memory[0x7809] >> 6) & 3) * 50;
        int input = channel == 6 ? 1200 : Math.Clamp(SupplyMillivolts, 0, 5500) / 2;
        int sample = Math.Clamp(input * 4095 / reference, 0, 4095);
        return (ushort)(sample << 4);
    }
}
