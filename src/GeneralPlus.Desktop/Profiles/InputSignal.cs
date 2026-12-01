// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

internal sealed record InputSignal
{
    public string Type { get; init; } = "gpio";
    public string? Port { get; init; }
    public int? Bit { get; init; }
    public bool? ActiveLow { get; init; }

    public void Validate()
    {
        if (Type == "powerKey" && Port is null && Bit is null && ActiveLow is null)
        {
            return;
        }
        if (Type != "gpio" || Port is null || Port.Length != 1 || Port[0] < 'A' || Port[0] > 'F'
            || Bit is null or < 0 or > 15 || ActiveLow is null)
        {
            throw new InvalidDataException("A signal must be powerKey, or gpio with port A–F, bit 0–15 and activeLow.");
        }
    }

    public void Apply(Gpl951xx machine, bool active)
    {
        if (Type == "powerKey")
        {
            machine.SetPowerKey(active);
            return;
        }
        machine.SetButton(0, ActiveLow!.Value ? active : !active, Port![0] - 'A', Bit!.Value);
    }
}
