// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>An entry of the device profile list; <paramref name="Id"/> "auto" lets the ROM decide.</summary>
internal sealed record ProfileChoice(string Id, string Name, string? Detail = null);
