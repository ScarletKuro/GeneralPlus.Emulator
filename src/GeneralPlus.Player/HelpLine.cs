// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>A line of the help dialog: a control, what it does the keys chosen for it and its buttons on a connected controller.</summary>
internal sealed record HelpLine(string Name, string Action, IReadOnlyList<string> Keys, IReadOnlyList<string> Buttons);
