// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>A control in the help dialog.</summary>
/// <param name="Id">The control, as <c>DeviceProfile.HelpControls</c> names it.</param>
/// <param name="Name">The name the interface shows it under.</param>
/// <param name="Keys">Codes of its default keys (see <see cref="KeyboardMap"/>); empty when it has none.</param>
/// <param name="Buttons">Names of its buttons on a game controller; empty when it has none.</param>
/// <param name="Action">What it does; may be empty.</param>
public sealed record HelpControl(string Id, string Name, IReadOnlyList<string> Keys, IReadOnlyList<string> Buttons, string Action);
