// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Replay;

/// <summary>Source-generated JSON metadata for the replay report, named as diagnostics JSON is.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ReplayReportDocument))]
internal sealed partial class ReplayJsonContext : JsonSerializerContext;
