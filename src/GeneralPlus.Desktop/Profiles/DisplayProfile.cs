// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed class DisplayProfile
{
    public int Width { get; init; } = 128;
    public int Height { get; init; } = 128;
    public bool ExternalLcd { get; init; }
    public InputSignal? SyncPin { get; init; }
}
