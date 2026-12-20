// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>One library image, identified by original content rather than card ID.</summary>
public sealed record CardInfo(string Hash, string Name, int Size, int CardId, int CardType);
