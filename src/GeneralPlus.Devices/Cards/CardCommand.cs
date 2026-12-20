// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>A card operation with an optional original image, filename or library hash.</summary>
public sealed record CardCommand(CardOperation Operation, string Name = "", string Hash = "", byte[]? Image = null);
