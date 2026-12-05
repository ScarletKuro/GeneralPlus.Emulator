// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Devices.Profiles;

/// <summary>Source-generated JSON metadata for device profiles.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 32)]
[JsonSerializable(typeof(DeviceProfile))]
internal sealed partial class DeviceProfileJsonContext : JsonSerializerContext;
