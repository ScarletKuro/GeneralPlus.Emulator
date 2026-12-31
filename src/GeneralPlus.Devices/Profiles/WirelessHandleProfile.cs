// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A battery handle that sends its keys to the board by radio, a word at a time. Buttons,
/// directions and accessory contacts in the handle are <c>wireless</c> signals, whose bit is the
/// one they set in the word.
/// </summary>
public sealed class WirelessHandleProfile
{
    /// <summary>Bits a handle sends.</summary>
    public const int WordBits = 10;

    /// <summary>The receiver's output, active while the handle transmits.</summary>
    public InputSignal Receiver { get; init; } = null!;

    internal void Validate()
    {
        if (Receiver is null)
        {
            throw new InvalidDataException("A wireless handle needs the receiver's pin.");
        }
        Receiver.Validate();
        if (Receiver.Type != "gpio")
        {
            throw new InvalidDataException("A wireless receiver's output must be a GPIO pin.");
        }
    }
}
