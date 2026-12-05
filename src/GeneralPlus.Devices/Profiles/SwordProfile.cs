// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A sword accessory: two identity contacts that report which sword is
/// inserted, and a two-pin quadrature encoder that reports insertion depth.
/// </summary>
/// <remarks>
/// It occupies the fourth input slot, leaving at most three primary buttons.
/// </remarks>
public sealed class SwordProfile
{
    /// <summary>The two GPIO identity contacts, least significant bit first.</summary>
    public InputSignal[] IdentityPins { get; init; } = [];
    /// <summary>The two GPIO encoder contacts, least significant phase bit first.</summary>
    public InputSignal[] EncoderPins { get; init; } = [];
    /// <summary>One to three selectable swords with distinct identity values.</summary>
    public SwordIdentity[] Identities { get; init; } = [];
    /// <summary>Encoder steps from withdrawn to fully inserted, 1–10000.</summary>
    public int MaximumDepth { get; init; }
    /// <summary>Encoder steps per second of emulated time while the sword moves, 1–48000.</summary>
    public int TransitionsPerSecond { get; init; }
    /// <summary>
    /// Emulated frames, 1–30, between the identity contacts engaging and the
    /// first encoder step, giving the firmware time to enable its inputs.
    /// </summary>
    public int EntryFrames { get; init; }
    /// <summary>
    /// The four encoder pin patterns in insertion order, starting at 0 and
    /// changing one pin per step; depth <c>d</c> shows entry <c>d % 4</c>.
    /// </summary>
    public int[] Phases { get; init; } = [];
}
