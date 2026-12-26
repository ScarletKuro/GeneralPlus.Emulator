// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>Reads the connected game controllers, all of them as one.</summary>
internal interface IControllerSource : IDisposable
{
    /// <summary>Whether any controller is connected, as of the last <see cref="Read"/>.</summary>
    bool Connected { get; }

    /// <summary>Notice controllers that came or went, and give what is held now.</summary>
    ControllerState Read();
}
