// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

/// <summary>run.json: the runtime, system and assembly hashes that produced a run.</summary>
public sealed record RunEnvironmentReport(int Version, string Runtime, string OS, string Architecture, string? SourceVersion,
    Dictionary<string, string> Assemblies);
