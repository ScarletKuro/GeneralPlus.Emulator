// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Replay;

/// <summary>
/// report.json: written as running when a replay starts, then as passed with
/// its results or as failed with the error. Fields a state lacks are omitted.
/// </summary>
internal sealed record ReplayReportDocument(
    int Version,
    bool Passed,
    string? Status = null,
    string? Error = null,
    int? ExitCode = null,
    int? Frames = null,
    int? Runs = null,
    string? Scenario = null,
    bool? Resumed = null,
    bool? DeterminismChecked = null,
    bool? Deterministic = null,
    bool? BaselineMatched = null,
    bool? StepChecked = null,
    FrameFingerprint? Final = null);
