// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed record MotionProfile
{
    public string Sensor { get; init; } = "sh3001";
    public InputSignal Clock { get; init; } = null!;
    public InputSignal Data { get; init; } = null!;
    public byte Address { get; init; } = 0x36;
}
