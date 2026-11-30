// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed class SwordProfile
{
    public InputSignal[] IdentityPins { get; init; } = [];
    public InputSignal[] EncoderPins { get; init; } = [];
    public SwordIdentity[] Identities { get; init; } = [];
    public int MaximumDepth { get; init; }
    public int TransitionsPerSecond { get; init; }
    public int EntryFrames { get; init; }
    public int[] Phases { get; init; } = [];
}
