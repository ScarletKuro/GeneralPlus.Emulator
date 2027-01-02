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
    private const ulong CyclesPerMillisecond = 96_000;
    // A beat of a song is 6.7 ms. The ROM masks its interrupt while it starts a voice, and loses a beat
    // that falls into that moment.
    private const ulong ReleaseTolerance = 7 * CyclesPerMillisecond;
    // The program cuts notes when it gets to it, which can be a frame earlier or later.
    private const ulong CutTolerance = 50 * CyclesPerMillisecond;

    /// <summary>The CPU cycles until the song released or stopped it, or until the recording ended.</summary>
    public ulong Length { get; init; }

    public NoteEnd End { get; init; }

    public bool SoundsLike(Note other)
        => this with { Frame = other.Frame, Channel = other.Channel, Length = other.Length, End = other.End } == other && LastsAsLongAs(other);

    private bool LastsAsLongAs(Note other)
    {
        // A note cut by the end of the recording would have gone on for some time.
        ulong tolerance = End == NoteEnd.Cut || other.End == NoteEnd.Cut ? CutTolerance : ReleaseTolerance;
        bool longEnough = End == NoteEnd.Recording || Length + tolerance >= other.Length;
        bool shortEnough = other.End == NoteEnd.Recording || Length <= other.Length + tolerance;
        return longEnough && shortEnough;
    }
}
