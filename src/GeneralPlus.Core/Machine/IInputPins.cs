// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Machine;

/// <summary>Board-driven GPIO levels, indexed from port A.</summary>
public interface IInputPins
{
    /// <summary>External levels before output direction and pin selection.</summary>
    ushort[] Buttons { get; }

    /// <summary>Pull a contact low when pressed, high when released.</summary>
    void SetButton(int button, bool down, int port, int firstBit);
}
