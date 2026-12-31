// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A removable accessory identified by static GPIO contacts; the selected
/// contacts become input defaults and survive CPU resets.
/// </summary>
public sealed class SelectorProfile
{
    /// <summary>The <see cref="Shape"/> of a jewel.</summary>
    public const string GemShape = "gem";
    /// <summary>The <see cref="Shape"/> of a cover that goes over the device and leaves its screen free.</summary>
    public const string CoverShape = "cover";
    /// <summary>The <see cref="Shape"/> of a baseball bat.</summary>
    public const string BatShape = "bat";
    /// <summary>The <see cref="Shape"/> of a tennis racket.</summary>
    public const string RacketShape = "racket";
    /// <summary>The <see cref="Shape"/> of a golf club.</summary>
    public const string ClubShape = "club";

    /// <summary>Display name of the accessory slot; defaults to <c>Accessory</c>.</summary>
    public string Name { get; init; } = "Accessory";
    /// <summary>How the accessories are drawn: <c>gem</c> (the default), <c>cover</c>, <c>bat</c>, <c>racket</c> or <c>club</c>.</summary>
    public string Shape { get; init; } = GemShape;
    /// <summary>Up to four GPIO identity contacts, least significant bit first.</summary>
    public InputSignal[] Pins { get; init; } = [];
    /// <summary>Choices with distinct values that fit the pins, up to one per contact pattern; the first must use value zero.</summary>
    public SelectorChoice[] Choices { get; init; } = [];
    /// <summary>Optional quadrature encoder that reads how far the accessory is pushed in, up to its <see cref="RotaryProfile.MaximumPosition"/>.</summary>
    public RotaryProfile? Encoder { get; init; }
    /// <summary>
    /// Optional button whose press puts a switch with two positions back to its first, as a
    /// catch springs a lid open.
    /// </summary>
    public string? ReleasedBy { get; init; }

    /// <summary>How one of the choices is drawn.</summary>
    public string ShapeOf(SelectorChoice choice) => choice.Shape ?? Shape;

    internal static bool IsShape(string? shape) => shape is GemShape or CoverShape or BatShape or RacketShape or ClubShape;
}
