// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Replay;

/// <summary>What one emulated frame cost and left in the watched RAM words.</summary>
/// <param name="Frame">Frame number from the start of the run.</param>
/// <param name="Step">Index of the script step the frame belongs to.</param>
/// <param name="Milliseconds">Host time of the frame and its input; the fastest run when the replay repeats.</param>
/// <param name="Instructions">CPU instructions the frame executed.</param>
/// <param name="Watches">Values of the watched RAM words after the frame, in option order.</param>
/// <param name="Fingerprint">State after the frame; captured only when an output directory or assertion needs it.</param>
internal sealed record FrameRecord(int Frame, int Step, string Inputs, double Milliseconds, ulong Instructions,
    ushort[] Watches, FrameFingerprint? Fingerprint);
