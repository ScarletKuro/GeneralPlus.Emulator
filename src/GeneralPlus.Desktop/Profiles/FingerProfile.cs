// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed class FingerProfile
{
    public InputSignal[] Contact { get; init; } = [];
    public Dictionary<string, InputSignal[]> Directions { get; init; } = new();
}
