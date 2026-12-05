// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;

namespace GeneralPlus.Diagnostics.Traces.Divergence;

/// <summary>expected.json or actual.json beside a divergence: one run's fingerprint, registers, CPU state and recent hardware events.</summary>
public sealed record DivergenceSide(FrameFingerprint Fingerprint, uint[] Registers, JsonElement Cpu, HardwareEvent[] RecentEvents);
