// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player.Tests;

/// <summary>A game controller that a test holds.</summary>
internal sealed class TestControllers : IControllerSource
{
    public bool Connected { get; set; }

    public ControllerState Held { get; set; }

    public bool Disposed { get; private set; }

    public ControllerState Read() => Held;

    public void Dispose() => Disposed = true;
}
