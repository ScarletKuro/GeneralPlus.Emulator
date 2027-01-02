// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// The board's LCD controller and optional vertical-blank output. The internal display
/// takes its size from the TFT controller the game programs; only an external LCD,
/// whose panel the CPU fills directly, declares one.
/// </summary>
public sealed record DisplayProfile
{
    /// <summary>External LCD panel width in pixels, 1–512; required with an external LCD and not allowed without one.</summary>
    public int? Width { get; init; }
    /// <summary>External LCD panel height in pixels, 1–256; required with an external LCD and not allowed without one.</summary>
    public int? Height { get; init; }
    /// <summary>
    /// Whether the board drives an external I80 RGB565 LCD controller that the CPU feeds with pixel
    /// data. A GPL162xx board has one with registers and a 320 x 240 picture on an 8-bit bus.
    /// </summary>
    public bool ExternalLcd { get; init; }
    /// <summary>
    /// Degrees the board turns the panel's picture clockwise (0, 90, 180 or 270), for a
    /// panel mounted on its side; defaults to 0.
    /// </summary>
    public int Rotation { get; init; }
    /// <summary>
    /// Data lines the external LCD is wired to: 16 (one transfer per pixel) or 8
    /// (two transfers, high byte first); defaults to 16.
    /// </summary>
    public int LcdBusWidth { get; init; } = 16;
    /// <summary>
    /// Whether the panel of a GPL162xx board's external LCD shows the picture's lines in the
    /// opposite order, which the program makes up for by sending them the other way.
    /// </summary>
    public bool FlippedVertically { get; init; }
    /// <summary>
    /// Optional GPIO signal that follows vertical blank on the emulated display
    /// clock; the pin must not also be assigned to an input.
    /// </summary>
    public InputSignal? SyncPin { get; init; }
}
