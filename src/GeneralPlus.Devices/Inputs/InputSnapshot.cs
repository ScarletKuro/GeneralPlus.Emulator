// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Devices;

/// <summary>What a player held and moved at one moment, which no save or checkpoint records.</summary>
public sealed class InputSnapshot
{
    private readonly DeviceInputs _inputs;

    internal InputSnapshot(DeviceInputs detached)
    {
        _inputs = detached;
    }

    /// <summary>
    /// Continues the inputs on another machine of the same device. The machine's pins are not touched:
    /// restore its checkpoint and input levels as well.
    /// </summary>
    public DeviceInputs Resume(IInputPins machine) => new(_inputs, machine, attach: true);
}
