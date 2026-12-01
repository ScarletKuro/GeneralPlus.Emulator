// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed class SelectorProfile
{
    public string Name { get; init; } = "Accessory";
    public InputSignal[] Pins { get; init; } = [];
    public SelectorChoice[] Choices { get; init; } = [];
}
