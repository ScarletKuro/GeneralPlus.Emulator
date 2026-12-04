// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Debug;

/// <summary>Source-generated JSON metadata for debugger requests, responses and results, named as diagnostics JSON is.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    IncludeFields = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(DebugRequest))]
[JsonSerializable(typeof(DebugResponse))]
[JsonSerializable(typeof(DebugCommands))]
[JsonSerializable(typeof(DebugMachineState))]
[JsonSerializable(typeof(DebugMemory))]
[JsonSerializable(typeof(DebugPeripherals))]
[JsonSerializable(typeof(DebugBreakpointRemoval))]
[JsonSerializable(typeof(DebugWatchpointRemoval))]
[JsonSerializable(typeof(DebugCleared))]
[JsonSerializable(typeof(DebugApplied))]
[JsonSerializable(typeof(DebugClosed))]
[JsonSerializable(typeof(DebugCapture))]
[JsonSerializable(typeof(DebugSaved))]
[JsonSerializable(typeof(DebugStop))]
[JsonSerializable(typeof(DisassembledInstruction[]))]
[JsonSerializable(typeof(uint[]))]
[JsonSerializable(typeof(MemoryWatchpoint[]))]
internal sealed partial class DebugJsonContext : JsonSerializerContext;
