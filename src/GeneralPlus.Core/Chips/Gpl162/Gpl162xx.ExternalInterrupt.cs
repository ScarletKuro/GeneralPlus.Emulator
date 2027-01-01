// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

// External interrupt 0 shares pin IOB8 (datasheet name EINT).
public sealed partial class Gpl162xx : ITimedInputMachine
{
    private const uint ExternalInterruptControl = 0x78a8;
    private const int ExternalEnable = 0x0001;
    private const int ExternalEnable1 = 0x0002;
    private const int ExternalRisingEdge = 0x0010;
    private const uint ExternalInterruptPort = 0x7868;
    private const int ExternalInterruptPin = 0x0100;
    private bool _externalLevel;
    private bool _externalPending;
    private ulong _inputsRestUntil;

    /// <inheritdoc/>
    public ulong CyclesPerSecond => ClockHz;

    /// <inheritdoc/>
    public Action<ulong>? SampleInputs
    {
        get;
        set
        {
            field = value;
            ScheduleNextEdge();
        }
    }

    /// <inheritdoc/>
    public ulong InputsRestUntil
    {
        get => _inputsRestUntil;
        set
        {
            _inputsRestUntil = value;
            ScheduleNextEdge();
        }
    }

    private void MapExternalInterrupt(RegisterMap map)
    {
        map.Declare(ExternalInterruptControl, ExternalInterruptControl, RegisterTiming.WriteMovesEdges);
        map.MapWrite(ExternalInterruptControl, (_, _, value) =>
        {
            if ((value & ExternalEnable1) != 0)
            {
                NoteUnmodelled("external interrupt 1");
            }
        });
    }

    private void ResetExternalInterrupt()
    {
        _externalLevel = false;
        _externalPending = false;
    }

    /// <summary>
    /// Takes the pin's level when the program starts as the one it was powered on with. Boards set
    /// their idle levels, and the boot code its pins, only after the reset, which is no edge.
    /// </summary>
    private void SettleExternalInterrupt()
    {
        if (Cycles == 0)
        {
            _externalLevel = ExternalPinHigh();
        }
    }

    private bool ExternalPinHigh() => (ReadGpioData(ExternalInterruptPort) & ExternalInterruptPin) != 0;

    /// <summary>Latches the selected edge of the pin while the interrupt is enabled.</summary>
    private void SampleExternalInterrupt()
    {
        bool high = ExternalPinHigh();
        if (high == _externalLevel)
        {
            return;
        }
        _externalLevel = high;
        ushort control = _memory[ExternalInterruptControl];
        bool selected = high == ((control & ExternalRisingEdge) != 0);
        _externalPending |= selected && (control & ExternalEnable) != 0;
    }
}
