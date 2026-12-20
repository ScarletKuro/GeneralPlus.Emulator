// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951xx;

/// <summary>
/// What loop fast-forward recorded since reset: iterations recorded, the
/// instructions executed while recording, and a fingerprint of everything
/// the analysis received (each instruction's address, opcode and cycles,
/// each data access, and each verdict). Two ways of recording that give the
/// same fingerprint handed the analysis the same evidence.
/// </summary>
/// <param name="Recordings">Recordings started.</param>
/// <param name="Instructions">Instructions executed while recording.</param>
/// <param name="Fingerprint">FNV-1a hash of the recorded evidence and verdicts, in order.</param>
public readonly record struct LoopRecordingStatistics(ulong Recordings, ulong Instructions, ulong Fingerprint);
