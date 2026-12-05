// SPDX-License-Identifier: GPL-2.0-or-later

using System.Text.Json.Serialization;
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>A device action applied before a zero-based frame; same-frame events keep file order.</summary>
/// <param name="Frame">Zero-based frame the action applies before.</param>
/// <param name="Action">A shared device action, such as <c>button.A</c> or <c>direction.right</c>.</param>
/// <param name="Value">The action's value: 1 to hold and 0 to release, or an action-specific amount.</param>
public sealed record InputEvent(int Frame, string Action, int Value = 1)
{
    /// <summary>The event as a command for <see cref="DeviceInputs.Apply"/>.</summary>
    [JsonIgnore]
    public InputCommand Command => new(Action, Value);
}
