// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.RuntimeBench;

/// <summary>A run's end state: a hash of RAM and the frame buffer, with the instruction count.</summary>
internal sealed record BenchmarkResult(string State);
