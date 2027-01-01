// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InternalRomCheck;

/// <summary>A note as the sound channel gets it: the wave, its mode, pan and volume, and its pitch.</summary>
/// <param name="Frame">The frame it starts in.</param>
/// <param name="Channel">The sound channel, which depends on the notes still sounding.</param>
/// <param name="Wave">The low word of the wave's address.</param>
/// <param name="Mode">The wave's format and the rest of its addresses.</param>
/// <param name="Loop">The low word of the address it repeats from.</param>
/// <param name="PanVolume">Pan and volume.</param>
/// <param name="Phase">The step through the wave per sample.</param>
internal sealed record Note(int Frame, int Channel, ushort Wave, ushort Mode, ushort Loop, ushort PanVolume, uint Phase)
{
    public bool SoundsLike(Note other) => this with { Frame = other.Frame, Channel = other.Channel } == other;
}
