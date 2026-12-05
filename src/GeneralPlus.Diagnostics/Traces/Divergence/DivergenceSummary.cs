// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Traces.Divergence;

/// <summary>difference.json: where two runs first diverged and which memory words differ.</summary>
public sealed record DivergenceSummary(int Version, string Reason, int Frame, FrameFingerprint? Expected,
    FrameFingerprint Actual, MemoryDifference[] Memory);
