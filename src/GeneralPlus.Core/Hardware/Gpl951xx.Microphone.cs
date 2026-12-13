// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    /// <summary>External signed microphone ADC sample supplied by the host, returned by data reads.</summary>
    /// <remarks>
    /// Like a physical input, the current host signal is released on reopening
    /// rather than saved as firmware state. Data reads return it in the format
    /// P_MICADC_Setup selects; analog gain and AGC remain unmodeled. The
    /// conversion count and IRQ latch are hardware state.
    /// </remarks>
    public short MicrophoneSample { get; set; }

    /// <summary>
    /// Optional time-varying microphone signal, given the master tick of each
    /// conversion: another emulated device's speaker heard through a link, for
    /// example. While set, every conversion stores the signal at its own time
    /// and data reads return the stored conversions in order; while null, reads
    /// return <see cref="MicrophoneSample"/> as before.
    /// </summary>
    /// <remarks>
    /// Like <see cref="MicrophoneSample"/>, it is host input: stored
    /// conversions are not checkpointed and are discarded on reset or restore.
    /// The callback must not touch the machine.
    /// </remarks>
    public Func<ulong, short>? MicrophoneSignal { get; set; }

    // Conversions waiting to be read, oldest first, as deep as the conversion count.
    private readonly short[] _microphoneConversions = new short[16];
    private int _firstConversion;
    private int _storedConversions;

    private void DiscardMicrophoneConversions()
    {
        _firstConversion = 0;
        _storedConversions = 0;
    }

    /// <summary>A conversion at master tick <paramref name="time"/>, which may precede <see cref="Cycles"/> within a catch-up span.</summary>
    private void MicrophoneTick(ulong time)
    {
        if ((_memory[0x79b0] & 0xa0) != 0xa0)
        {
            return;
        }
        if (MicrophoneSignal is { } signal)
        {
            if (_storedConversions == _microphoneConversions.Length)
            {
                // Overrun: the oldest conversion is lost, as the count saturates.
                _firstConversion = (_firstConversion + 1) % _microphoneConversions.Length;
                _storedConversions--;
            }
            _microphoneConversions[(_firstConversion + _storedConversions) % _microphoneConversions.Length] = signal(time);
            _storedConversions++;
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
        short sample = MicrophoneSample;
        if (MicrophoneSignal is { } signal)
        {
            if (_storedConversions == 0)
            {
                sample = signal(Cycles);
            }
            else
            {
                sample = _microphoneConversions[_firstConversion];
                _firstConversion = (_firstConversion + 1) % _microphoneConversions.Length;
                _storedConversions--;
            }
        }
        return MicrophoneData(sample);
    }

    /// <summary>
    /// A sample as P_MICADC_Setup bit 12 formats it: two's complement with
    /// C_MICADC_SignData, otherwise unsigned with silence at 0x8000.
    /// </summary>
    private ushort MicrophoneData(short sample)
    {
        return (_memory[0x79b0] & 0x1000) != 0 ? (ushort)sample : (ushort)(sample ^ 0x8000);
    }
}
