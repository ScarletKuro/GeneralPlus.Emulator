// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

internal abstract partial class LoopFastForward
{
    private const ulong FingerprintStart = 14695981039346656037UL;

    // Verdicts in the fingerprint.
    private const ulong RecordingStarted = 1;
    private const ulong EdgeInside = 2;
    private const ulong NotFixedPoint = 3;
    private const ulong Inconclusive = 4;
    private const ulong Accepted = 5;
    private const ulong Rejected = 6;
    private const ulong Cancelled = 7;

    private ulong _recordings;
    private ulong _recordedInstructions;
    private ulong _fingerprint = FingerprintStart;

    /// <summary>Instructions accounted by fast-forward instead of executed, since reset.</summary>
    public ulong SkippedInstructions { get; private set; }

    /// <summary>The recordings since reset and a fingerprint of the evidence they gave the analysis.</summary>
    public LoopRecordingStatistics Recordings => new(_recordings, _recordedInstructions, _fingerprint);

    private void ResetStatistics()
    {
        SkippedInstructions = 0;
        _recordings = 0;
        _recordedInstructions = 0;
        _fingerprint = FingerprintStart;
    }

    private void Fingerprint(ulong value)
    {
        _fingerprint = (_fingerprint ^ value) * 1099511628211UL;
    }
}
