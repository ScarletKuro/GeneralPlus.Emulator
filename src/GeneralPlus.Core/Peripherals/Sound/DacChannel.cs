// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>
/// One audio DAC channel: a 16-word FIFO that software or DMA fills and the
/// sample clock drains. Bit names follow the vendor header of the related
/// GPL951xx (P_CHA_Ctrl, P_CHA_FIFO).
/// </summary>
internal sealed class DacChannel
{
    private const int Capacity = 16;
    private const ushort EmptyFlag = 0x8000;
    private const ushort EmptyInterrupt = 0x4000;
    private const ushort EnableBit = 0x2000;
    private const ushort SignedBit = 0x0800;
    private const ushort FullFlag = 0x8000;
    private const ushort UnderrunFlag = 0x4000;
    private const ushort ResetBit = 0x0100;
    private const ushort ThresholdBits = 0x00f0;

    private readonly ushort[] _words = new ushort[Capacity];
    private int _first;
    private int _count;
    private bool _underrun;
    private ushort _threshold;

    /// <summary>Control register: enable, format and the FIFO-empty interrupt.</summary>
    public ushort Control { get; private set; }

    /// <summary>The value on the DAC, held between sample clocks and through an underrun.</summary>
    public short Sample { get; private set; }

    public bool Enabled => (Control & EnableBit) != 0;

    /// <summary>Words the FIFO can still take. DMA refills it whenever there is any room.</summary>
    public int Room => Capacity - _count;

    public bool HasRoom => _count < Capacity;

    // A zero threshold sets the flag once the FIFO has run out.
    private int Threshold => Math.Max(_threshold >> 4, 1);

    public bool InterruptPending => (Control & (EmptyFlag | EmptyInterrupt)) == (EmptyFlag | EmptyInterrupt);

    /// <summary>FIFO status: full and underrun flags, threshold, and the fill level.</summary>
    public ushort Status => (ushort)((_count == Capacity ? FullFlag : 0)
        | (_underrun ? UnderrunFlag : 0) | _threshold | Math.Min(_count, 15));

    public void Reset()
    {
        ClearWords();
        Array.Clear(_words);
        Control = 0;
        Sample = 0;
        _threshold = 0;
    }

    /// <summary>Writes the control register; writing the empty flag clears it.</summary>
    public void WriteControl(ushort value)
    {
        Control = (ushort)((Control & ~value & EmptyFlag) | (value & ~EmptyFlag));
        if (!Enabled)
        {
            Sample = 0;
        }
    }

    /// <summary>Sets the request threshold, and empties the FIFO when the reset bit is written.</summary>
    public void WriteStatus(ushort value)
    {
        _threshold = (ushort)(value & ThresholdBits);
        if ((value & ResetBit) != 0)
        {
            ClearWords();
        }
    }

    /// <summary>Queues one sample; a full FIFO drops it.</summary>
    public void Write(ushort value)
    {
        if (_count < Capacity)
        {
            _words[(_first + _count++) % Capacity] = value;
            // A handler can acknowledge the request just by refilling the FIFO.
            if (_count >= Threshold)
            {
                Control &= unchecked((ushort)~EmptyFlag);
            }
        }
    }

    /// <summary>One sample clock: the next queued word reaches the DAC.</summary>
    /// <param name="signed">Whether queued words are two's complement rather than offset binary.</param>
    public void Clock(bool signed)
    {
        if (_count == 0)
        {
            _underrun = true;
        }
        else
        {
            ushort word = _words[_first];
            _first = (_first + 1) % Capacity;
            _count--;
            Sample = (short)(signed ? word : word ^ 0x8000);
        }
    }

    /// <summary>Sets the empty flag if the FIFO, after any refill, is below its threshold.</summary>
    public void UpdateEmptyFlag()
    {
        if (_count < Threshold)
        {
            Control |= EmptyFlag;
        }
    }

    /// <summary>Sample clocks until the empty flag interrupts without a refill; <see cref="long.MaxValue"/> when it cannot.</summary>
    public long ClocksUntilEmptyFlag()
    {
        return (Control & (EmptyFlag | EmptyInterrupt)) == EmptyInterrupt
            ? Math.Max(_count - Threshold + 1, 1)
            : long.MaxValue;
    }

    /// <summary>Whether this channel's own control register selects two's complement samples.</summary>
    public bool Signed => (Control & SignedBit) != 0;

    internal void Archive(SessionArchive archive)
    {
        archive.Values(_words);
        _first = archive.I32(_first);
        _count = archive.I32(_count);
        _underrun = archive.Boolean(_underrun);
        _threshold = archive.U16(_threshold);
        Control = archive.U16(Control);
        Sample = archive.I16(Sample);
        if (_first is < 0 or >= Capacity || _count is < 0 or > Capacity || (_threshold & ~ThresholdBits) != 0)
        {
            throw new InvalidDataException("Invalid DAC FIFO state.");
        }
    }

    private void ClearWords()
    {
        _first = 0;
        _count = 0;
        _underrun = false;
    }
}
