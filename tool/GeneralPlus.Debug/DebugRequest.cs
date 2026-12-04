// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Debug;

/// <summary>One parsed command line; fields a command does not use keep their defaults.</summary>
public sealed class DebugRequest
{
    public string Command { get; set; } = "state";
    public string? Address { get; set; }
    public int Count { get; set; } = 1;
    public long Limit { get; set; } = 10000000;
    public string Access { get; set; } = "w";
    public string? Action { get; set; }
    public int Value { get; set; } = 1;
    public string? Path { get; set; }
}
