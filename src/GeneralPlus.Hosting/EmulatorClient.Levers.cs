// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// The brake and power handles of a train and the gear lever of a car, which stay at the notch they were moved to.
public sealed partial class EmulatorClient
{
    /// <summary>Selected brake notch, from released to full.</summary>
    public int Brake { get; private set; }

    /// <summary>Selected power notch, from off to fast.</summary>
    public int Power { get; private set; }

    /// <summary>Selected notch of the gear lever, counted from the top from 0.</summary>
    public int Gear { get; private set; }

    private void SetGear(int notch)
    {
        if (Controls?.GearLever is not { } lever || notch < 0 || notch >= lever.Notches.Length || notch == Gear)
        {
            return;
        }
        Gear = notch;
        _host.SendInput(new InputCommand(InputActions.Gear, notch));
        Changed?.Invoke();
    }

    // A key moves a handle by one notch.
    private void StepLever(string action, int step)
    {
        if (action == InputActions.Gear)
        {
            SetGear(Gear + step);
            return;
        }
        SetLever(new InputCommand(action, (action == InputActions.Brake ? Brake : Power) + step));
    }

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
