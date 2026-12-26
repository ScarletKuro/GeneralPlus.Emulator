// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Machine;

/// <summary>A machine whose board has an infrared LED and an infrared receiver on GPIO pins.</summary>
/// <remarks>Both callbacks belong to the host: they are not saved and a reset keeps them.</remarks>
public interface IInfraredMachine : ITimedInputMachine
{
    /// <summary>Called with the machine time whenever the program changes the level of the LED's pin.</summary>
    Action<ulong>? InfraredLedChanged { get; set; }

    /// <summary>
    /// Whether the receiver detects infrared light at a machine time, asked each time the
    /// program reads the receiver's port; no light without a callback. Times never go back.
    /// </summary>
    Func<ulong, bool>? InfraredReceived { get; set; }
}
