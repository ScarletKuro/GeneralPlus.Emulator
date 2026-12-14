// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Devices;

/// <summary>Generated metadata for card commands and library metadata.</summary>
[JsonSerializable(typeof(CardCommand))]
[JsonSerializable(typeof(CardSlotState))]
[JsonSerializable(typeof(CardInfo))]
[JsonSerializable(typeof(CardInfo[]))]
public partial class CardJsonContext : JsonSerializerContext;
