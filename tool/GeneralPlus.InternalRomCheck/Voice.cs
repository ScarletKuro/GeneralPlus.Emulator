// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InternalRomCheck;

/// <summary>A recorded voice as the sound channel gets it.</summary>
/// <param name="frame">The frame it starts in.</param>
internal sealed class Voice(int frame)
{
    // The ROM decodes a voice in pieces when the program calls it, two ahead of the one that plays.
    private const int Piece = 88;
    private const int PieceBuffer = 2 * Piece;
    // What the sides can play more of a voice before the same button cuts it: eight frames at 12 kHz.
    private const int CutTolerance = 3200;
    // Fewer are often just silence, which says nothing about a voice that was cut.
    private const int LeastCompared = 64;
    // The interrupt can still write a few samples while the ROM waits for a cut channel to stop.
    private const int StopSamples = 16;

    public int Frame { get; } = frame;

    /// <summary>Every sample the channel got: silence while it is set up, the voice, and silence when it stops.</summary>
    public List<ushort> Samples { get; } = [];

    /// <summary>Whether the voice reached its end; otherwise the program cut it, or the recording ended.</summary>
    public bool Finished { get; set; }

    /// <summary>Whether the channel was set up and played nothing.</summary>
    public bool IsEmpty => Samples.Count <= 2;

    /// <summary>
    /// Compares a voice of the ROM with one of the services. A program too busy to let the ROM decode
    /// the next piece in time hears the one before the last again; the services are never late.
    /// </summary>
    /// <param name="model">The voice of the services.</param>
    /// <param name="repeats">How many pieces the ROM repeated.</param>
    /// <returns>Whether the samples are the same otherwise, and the ends where they can be.</returns>
    public bool SoundsLike(Voice model, out int repeats)
    {
        repeats = 0;
        if (IsEmpty || model.IsEmpty)
        {
            return IsEmpty && model.IsEmpty;
        }
        if (Finished != model.Finished)
        {
            return false;
        }
        int end = Finished ? 1 : StopSamples;
        int own = 0;
        int other = 0;
        while (own < Samples.Count - end && other < model.Samples.Count - end)
        {
            if (Samples[own] == model.Samples[other])
            {
                own++;
                other++;
            }
            else if (RepeatsPieceAt(own))
            {
                own += Piece;
                repeats++;
            }
            else
            {
                return false;
            }
        }
        int longer = Samples.Count - (repeats * Piece) - model.Samples.Count;
        // The ROM notices the end when the program next calls it, before the following piece has played:
        // a whole piece more or anything less is a difference.
        return Finished ? longer is >= 0 and < Piece : Math.Abs(longer) <= CutTolerance && other >= LeastCompared;
    }

    private bool RepeatsPieceAt(int start)
    {
        return start >= PieceBuffer && start + Piece < Samples.Count
            && Samples.Skip(start).Take(Piece).SequenceEqual(Samples.Skip(start - PieceBuffer).Take(Piece));
    }

    public override string ToString() => $"{Samples.Count} samples from frame {Frame}, {(Finished ? "finished" : "cut")}";
}
