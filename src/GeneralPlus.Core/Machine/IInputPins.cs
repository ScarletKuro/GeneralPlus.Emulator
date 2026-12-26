// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Machine;

/// <summary>The GPIO pins as the board drives and sees them, with ports numbered from port A.</summary>
public interface IInputPins
{
    /// <summary>External levels before output direction and pin selection.</summary>
    ushort[] Buttons { get; }

    /// <summary>Pull a contact low when pressed, high when released.</summary>
    void SetButton(int button, bool down, int port, int firstBit);

    /// <summary>The levels on a port's pins: the program's on its outputs, the board's on the others.</summary>
    ushort ReadPins(int port);
}
