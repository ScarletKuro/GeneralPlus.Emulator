// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

public sealed class RotaryProfile
{
    public InputSignal[] Pins { get; init; } = [];
    public int TransitionsPerSecond { get; init; } = 120;
}
