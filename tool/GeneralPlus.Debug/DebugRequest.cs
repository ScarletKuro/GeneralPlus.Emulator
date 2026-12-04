// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;

namespace GeneralPlus.Debug;

public sealed class DebugRequest
{
    public JsonElement? Id { get; set; }
    public string Command { get; set; } = "state";
    public string? Address { get; set; }
    public int Count { get; set; } = 1;
    public string Access { get; set; } = "w";
    public string? Action { get; set; }
    public int Value { get; set; } = 1;
    public string? Path { get; set; }
}
