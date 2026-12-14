// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>Card library and currently inserted image.</summary>
public sealed record CardSlotState(CardInfo[] Cards, string? InsertedHash, string? InsertedName);
