// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InternalRomCheck;

/// <summary>A recorded voice as the sound channel gets it.</summary>
/// <param name="Frame">The frame it starts in.</param>
/// <param name="Samples">Its samples until it ends or the program stops it.</param>
internal sealed record Voice(int Frame, List<ushort> Samples)
{
    /// <summary>Whether two are the same as far as both were played; the last sample is the silence that stops one.</summary>
    public bool SoundsLike(Voice other)
    {
        int common = Math.Max(Math.Min(Samples.Count, other.Samples.Count) - 1, 0);
        return Samples.Take(common).SequenceEqual(other.Samples.Take(common));
    }
}
