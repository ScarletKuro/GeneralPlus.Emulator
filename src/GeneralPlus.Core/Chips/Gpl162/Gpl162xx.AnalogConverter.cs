// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

// The converter's manual mode, as in the GPL162002A programming guide. Firmware uses it to
// measure the battery, and the last bits of that measurement as random numbers. Conversions
// finish at once, and their interrupt is not modelled.
public sealed partial class Gpl162xx
{
    private const uint ManualConversionControl = 0x7961;
    private const uint ManualConversionData = 0x7962;
    private const int ConversionFinished = 0x8000;
    private const int ConversionReady = 0x0080;
    private const int StartConversion = 0x0040;
    // A charged battery, which firmware scales to 0–6.6 V. Zero would make it ask for new ones.
    private const ushort BatterySample = 0xc000;
    // The twelve bits of a sample are the register's upper ones. The spread is assumed: about 50 mV.
    private const int SampleShift = 4;
    private const int NoiseBits = 5;

    private void MapAnalogConverter(RegisterMap map)
    {
        map.MapRead(ManualConversionControl, address => (ushort)((_memory[address] & ~StartConversion) | ConversionReady));
        map.MapWrite(ManualConversionControl, (address, old, value) =>
        {
            // Writing a one clears the flag, and a conversion started by the same write sets it again.
            bool finished = (value & StartConversion) != 0 || (old & ~value & ConversionFinished) != 0;
            _memory[address] = (ushort)((value & ~ConversionFinished) | (finished ? ConversionFinished : 0));
            if ((value & StartConversion) != 0)
            {
                _memory[ManualConversionData] = (ushort)(BatterySample | (ConversionNoise() << SampleShift));
            }
        });
        map.MapWrite(ManualConversionData, (address, old, _) => _memory[address] = old);
    }

    // No two conversions of a real converter agree in their last bits. The time of the conversion
    // scatters them here, so that a replay still repeats exactly.
    private int ConversionNoise()
    {
        return (int)(((ulong)Cpu.PendingCycles * 0x9e3779b97f4a7c15) >> (64 - NoiseBits));
    }

    /// <summary>Gives a save of a release that kept no sample the one those releases always read.</summary>
    private void RestoreConversion()
    {
        if (_memory[ManualConversionData] == 0)
        {
            _memory[ManualConversionData] = BatterySample;
        }
    }
}
