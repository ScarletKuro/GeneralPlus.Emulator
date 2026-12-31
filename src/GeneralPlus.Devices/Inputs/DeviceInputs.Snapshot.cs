// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Devices;

public sealed partial class DeviceInputs
{
    /// <summary>Copies every held input and every movement under way.</summary>
    internal DeviceInputs(DeviceInputs source, IInputPins machine, bool attach)
    {
        _pins = machine;
        _accessories = machine as IAccessoryMachine;
        _motionBoard = machine as IMotionMachine;
        _timed = machine as ITimedInputMachine;
        _controls = source._controls;
        _sample = Sample;
        _directions = [.. source._directions];
        _wheelSide = source._wheelSide;
        _aiming = source._aiming;
        _scheduled = new Queue<(int Slot, bool Down, ulong Time)>(source._scheduled);
        _motionActivity = source._motionActivity;
        _motionHeld = source._motionHeld;
        SelectedAccessory = source.SelectedAccessory;
        _fittedAccessory = source._fittedAccessory;
        _accessoryDepth = source._accessoryDepth;
        _slotEmptyUntil = source._slotEmptyUntil;
        Sword = source.Sword?.Copy();
        HardButton = source.HardButton?.Copy();
        Motion = source.Motion?.Copy();
        Movement = source.Movement?.Copy();
        Straw = source.Straw?.Copy();
        Touch = source.Touch?.Copy();
        Barcode = source.Barcode?.Copy();
        Wireless = source.Wireless?.Copy();
        FootMat = source.FootMat?.Copy();
        Rotary = source.Rotary?.Copy();
        Nfc = machine is Gpl951xx board ? source.Nfc?.Copy(board) : null;
        if (attach)
        {
            Nfc?.PresentAgain();
            UpdateSampling();
        }
    }

    /// <summary>Remembers what is held and moving now, to continue from it on another machine.</summary>
    public InputSnapshot Capture() => new(new DeviceInputs(this, _pins, attach: false));
}
