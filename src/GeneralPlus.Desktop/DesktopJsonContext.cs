// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Desktop;

/// <summary>Source-generated JSON metadata for desktop configuration files.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 32)]
[JsonSerializable(typeof(BindingConfiguration))]
internal sealed partial class DesktopJsonContext : JsonSerializerContext;
