// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    /// <summary>External signed microphone ADC sample supplied by the host, returned by data reads.</summary>
    /// <remarks>
    /// Like a physical input, the current host signal is released on reopening
    /// rather than saved as firmware state. Analog gain and queued sample
    /// history remain unmodeled; data reads use the current host signal. The
    /// conversion count and IRQ latch are hardware state.
    /// </remarks>
    public short MicrophoneSample { get; set; }

    private void MicrophoneTick()
    {
        if ((_memory[0x79b0] & 0xa0) != 0xa0)
        {
            return;
        }

        int count = Math.Min(16, (_memory[0x79b3] & 31) + 1);
        _memory[0x79b3] = (ushort)((_memory[0x79b3] & 0xffe0) | count);
        int threshold = (_memory[0x79b3] >> 5) & 31;
        if (count >= Math.Max(1, threshold))
        {
            _memory[0x79b3] |= 0x8000;
        }
    }

    private ushort ReadMicrophone()
    {
        int count = _memory[0x79b3] & 31;
        if (count != 0)
        {
            count--;
            _memory[0x79b3] = (ushort)((_memory[0x79b3] & 0xffe0) | count);
        }
        if ((_memory[0x79b3] & 0x800) != 0
            && count < Math.Max(1, (_memory[0x79b3] >> 5) & 31))
        {
            _memory[0x79b3] &= 0x7fff;
            UpdateInterrupts();
        }
        return (ushort)MicrophoneSample;
    }
}
