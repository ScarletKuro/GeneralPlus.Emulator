// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Devices.Profiles;

/// <summary>How a card's bars hold its number.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BarcodeSymbology>))]
public enum BarcodeSymbology
{
    /// <summary>
    /// A start guard, then six digits in the EAN "L" patterns: an unchecked prefix, the four-digit
    /// number and a check digit, the other five digits' sum modulo ten.
    /// </summary>
    Digits,

    /// <summary>
    /// Six bits, lowest first, each a bar and a space of which one is wide: the bar for a set bit.
    /// A bar and a wide space lead in; three narrow bars lead out, or two when the number has 64
    /// added. The unequal ends let a reader take the card in either direction.
    /// </summary>
    WideNarrow
}
