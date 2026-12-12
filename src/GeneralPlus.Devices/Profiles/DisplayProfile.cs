// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>The board's LCD geometry, controller and optional vertical-blank output.</summary>
public sealed record DisplayProfile
{
    /// <summary>Panel width in pixels, 1–640 (at most 512 with an external LCD); defaults to 128.</summary>
    public int Width { get; init; } = 128;
    /// <summary>Panel height in pixels, 1–480 (at most 256 with an external LCD); defaults to 128.</summary>
    public int Height { get; init; } = 128;
    /// <summary>Whether the board drives an external I80 RGB565 LCD controller that the CPU feeds with pixel data.</summary>
    public bool ExternalLcd { get; init; }
    /// <summary>
    /// Data lines the external LCD is wired to: 16 (one transfer per pixel) or 8
    /// (two transfers, high byte first); defaults to 16.
    /// </summary>
    public int LcdBusWidth { get; init; } = 16;
    /// <summary>
    /// Optional GPIO signal that follows vertical blank on the emulated display
    /// clock; the pin must not also be assigned to an input.
    /// </summary>
    public InputSignal? SyncPin { get; init; }
}
