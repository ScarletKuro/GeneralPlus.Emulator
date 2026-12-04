// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Replay;

/// <summary>What one emulated frame cost and left in the watched RAM words.</summary>
/// <param name="Frame">Frame number from the start of the script.</param>
/// <param name="Step">Index of the script step the frame belongs to.</param>
/// <param name="Milliseconds">Host time of the frame; the fastest run when the script repeats.</param>
/// <param name="Instructions">CPU instructions the frame executed.</param>
/// <param name="Watches">Values of the watched RAM words after the frame, in option order.</param>
internal sealed record FrameRecord(int Frame, int Step, string Inputs, double Milliseconds, ulong Instructions,
    ushort[] Watches, FrameFingerprint Fingerprint);
