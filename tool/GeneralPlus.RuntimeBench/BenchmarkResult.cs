// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.RuntimeBench;

/// <summary>A run's end state (a hash of RAM and the frame buffer, with the instruction count) and the blocks compiled and found not compilable.</summary>
internal sealed record BenchmarkResult(string State, int CompiledBlocks, int UncompilableBlocks);
