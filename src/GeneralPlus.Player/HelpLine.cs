// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>A line of the help dialog: a control, what it does and the keys chosen for it.</summary>
internal sealed record HelpLine(string Name, string Action, IReadOnlyList<string> Keys);
