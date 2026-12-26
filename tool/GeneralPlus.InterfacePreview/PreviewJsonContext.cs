// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.InterfacePreview;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PreviewProfile[]))]
internal sealed partial class PreviewJsonContext : JsonSerializerContext;
