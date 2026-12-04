// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Debug;

/// <summary>One parsed command line; fields a command does not use keep their defaults.</summary>
public sealed class DebugRequest
{
    public string Command { get; set; } = "state";

    /// <summary>A number (0x for hexadecimal) or a label name.</summary>
    public string? Address { get; set; }

    public int Count { get; set; } = 1;
    public long Limit { get; set; } = 10000000;
    public string Access { get; set; } = "w";

    /// <summary>The value a watchpoint must see, from "=VALUE".</summary>
    public ushort? Match { get; set; }

    public string? Action { get; set; }
    public int Value { get; set; } = 1;

    /// <summary>A file path, or a label's name.</summary>
    public string? Text { get; set; }

    public string Note { get; set; } = "";
}
