// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.RuntimeBench;

/// <summary>
/// A run's end state (a hash of RAM and the frame buffer, with the instruction
/// count), the host time of its timed frames, and the blocks compiled, found
/// not compilable, and interpreted again after leaving their generated code on
/// most runs.
/// </summary>
internal sealed record BenchmarkResult(string State, double Milliseconds, int CompiledBlocks, int UncompilableBlocks, int InterpretedAgainBlocks);
