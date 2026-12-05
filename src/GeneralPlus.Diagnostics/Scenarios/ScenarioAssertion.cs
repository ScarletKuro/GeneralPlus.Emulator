// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>Checks an observation after Frame completed frames (one-based).</summary>
public sealed record ScenarioAssertion(int Frame, string Kind, string Expected, string? Address = null, string Operator = "eq");
