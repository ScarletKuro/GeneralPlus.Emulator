// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>A host could not do what the interface asked; the message is shown to the player.</summary>
public sealed class EmulatorHostException : Exception
{
    /// <summary>A failure with a message for the player.</summary>
    public EmulatorHostException(string message) : base(message)
    {
    }

    /// <summary>A failure with a message for the player, caused by another exception.</summary>
    public EmulatorHostException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
