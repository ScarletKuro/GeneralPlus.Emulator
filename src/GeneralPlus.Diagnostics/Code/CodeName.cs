// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>A name for an address in the exported memory.</summary>
public sealed record CodeName(uint Address, string Name, string Note = "");
