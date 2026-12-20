// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// An I/O port whose data register latches writes, as a chip lays it out for
/// <see cref="LoopValueFlow"/>: a write to <see cref="Data"/> also stores into
/// <see cref="Latch"/>, and reads of the data register and of
/// <see cref="KeyLatch"/> return the latch in output bits and edge-stable pins
/// elsewhere.
/// </summary>
/// <param name="Data">The data register.</param>
/// <param name="Latch">The output latch the data register stores into.</param>
/// <param name="KeyLatch">A key-change latch that samples the same port.</param>
internal readonly record struct LatchedPort(uint Data, uint Latch, uint KeyLatch);
