// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

// The converter's manual mode, as in the GPL162002A programming guide. Firmware uses it to
// measure the battery. Conversions finish at once, and their interrupt is not modelled.
public sealed partial class Gpl162xx
{
    private const uint ManualConversionControl = 0x7961;
    private const uint ManualConversionData = 0x7962;
    private const int ConversionFinished = 0x8000;
    private const int ConversionReady = 0x0080;
    private const int StartConversion = 0x0040;
    // A charged battery, which firmware scales to 0–6.6 V. Zero would make it ask for new ones.
    private const ushort BatterySample = 0xc000;

    private void MapAnalogConverter(RegisterMap map)
    {
        map.MapRead(ManualConversionControl, address => (ushort)((_memory[address] & ~StartConversion) | ConversionReady));
        map.MapWrite(ManualConversionControl, (address, old, value) =>
        {
            // Writing a one clears the flag, and a conversion started by the same write sets it again.
            bool finished = (value & StartConversion) != 0 || (old & ~value & ConversionFinished) != 0;
            _memory[address] = (ushort)((value & ~ConversionFinished) | (finished ? ConversionFinished : 0));
        });
        map.MapRead(ManualConversionData, static _ => BatterySample);
    }
}
