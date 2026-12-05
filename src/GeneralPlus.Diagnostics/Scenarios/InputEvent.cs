// SPDX-License-Identifier: GPL-2.0-or-later

using System.Text.Json.Serialization;
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>Applied before the zero-based frame; same-frame events retain file order.</summary>
public sealed record InputEvent(int Frame, string Action, int Value = 1)
{
    [JsonIgnore]
    public InputCommand Command => new(Action, Value);
}
