// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Web.Emulation;

[JsonSerializable(typeof(string[]))]
internal sealed partial class ImportedProfilesJsonContext : JsonSerializerContext;
