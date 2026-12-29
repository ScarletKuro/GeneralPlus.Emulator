// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

// An infrared LED and a demodulating receiver on GPIO pins. The program makes the
// carrier and the bits itself; the receiver pulls its pin low while it detects light.
public sealed partial class Gpl162xx : IInfraredMachine
{
    private bool _hasInfrared;
    private PortPin _infraredLed;
    private PortPin _infraredReceiver;
    private bool _infraredLedHigh;

    /// <inheritdoc/>
    public Action<ulong>? InfraredLedChanged { get; set; }

    /// <inheritdoc/>
    public Func<ulong, bool>? InfraredReceived { get; set; }

    /// <summary>Wires an infrared LED and receiver; the receiver's pin then no longer reads <see cref="Buttons"/>.</summary>
    public void ConnectInfrared(PortPin led, PortPin receiver)
    {
        CheckPin(led, nameof(led));
        CheckPin(receiver, nameof(receiver));
        ArgumentOutOfRangeException.ThrowIfEqual(receiver, led);
        _infraredLed = led;
        _infraredReceiver = receiver;
        _hasInfrared = true;
        SyncInfraredLed();
    }

    /// <summary>Takes the LED's level from the pins after a reset or restore, which is no flash.</summary>
    private void SyncInfraredLed()
    {
        _infraredLedHigh = _hasInfrared && InfraredLedHigh();
    }

    private bool InfraredLedHigh()
    {
        int data = PortData(_infraredLed.Port);
        return (_memory[data + 1] & _memory[data + 2] & (1 << _infraredLed.Bit)) != 0;
    }

    private void UpdateInfraredLed()
    {
        if (!_hasInfrared)
        {
            return;
        }
        bool high = InfraredLedHigh();
        if (high != _infraredLedHigh)
        {
            _infraredLedHigh = high;
            InfraredLedChanged?.Invoke(Cycles);
        }
    }

    private bool InfraredReceiverHigh() => InfraredReceived is not { } received || !received(Cycles);
}
