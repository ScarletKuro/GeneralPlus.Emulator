// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>A line of the keyboard dialog: a function and its key.</summary>
/// <param name="Code">The function's code in <see cref="KeyLayout"/>.</param>
/// <param name="Name">What the key does.</param>
/// <param name="Key">The key's name, or a prompt while the next key pressed becomes it.</param>
internal sealed record KeyChoice(string Code, string Name, string Key);
