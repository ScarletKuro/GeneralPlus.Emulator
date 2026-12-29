// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// The brake and power handles of a train, which stay at the notch they were moved to.
public sealed partial class EmulatorClient
{
    /// <summary>Selected brake notch, from released to full.</summary>
    public int Brake { get; private set; }

    /// <summary>Selected power notch, from off to fast.</summary>
    public int Power { get; private set; }

    private void SetLever(InputCommand command)
    {
        bool brake = command.Action == InputActions.Brake;
        if (command.Value is < 0 or > 2 || command.Value == (brake ? Brake : Power))
        {
            return;
        }
        if (brake)
        {
            Brake = command.Value;
        }
        else
        {
            Power = command.Value;
        }
        _host.SendInput(command);
        Changed?.Invoke();
    }
}
