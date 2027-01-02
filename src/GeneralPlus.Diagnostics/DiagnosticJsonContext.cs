// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;
using GeneralPlus.Diagnostics.Traces.Divergence;

namespace GeneralPlus.Diagnostics;

/// <summary>
/// Source-generated JSON metadata for scenarios, traces and reports: camel-case
/// names, public fields included (CPU state, whose register files are inline
/// arrays written as number arrays), and unknown properties refused.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    IncludeFields = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = [typeof(CpuRegistersJsonConverter), typeof(CpuRegisterBankJsonConverter)])]
[JsonSerializable(typeof(ReplayScenario))]
[JsonSerializable(typeof(TraceMetadata))]
[JsonSerializable(typeof(FrameSnapshot))]
[JsonSerializable(typeof(FrameFingerprint))]
[JsonSerializable(typeof(CpuState))]
[JsonSerializable(typeof(DeviceProfile))]
[JsonSerializable(typeof(DivergenceSummary))]
[JsonSerializable(typeof(DivergenceSide))]
[JsonSerializable(typeof(RunEnvironmentReport))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class DiagnosticJsonContext : JsonSerializerContext;
