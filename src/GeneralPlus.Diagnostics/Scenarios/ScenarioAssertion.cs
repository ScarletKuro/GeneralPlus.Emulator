// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>Checks an observation after <paramref name="Frame"/> completed frames.</summary>
/// <param name="Frame">Completed frames, one-based, after which the check runs.</param>
/// <param name="Kind">
/// What to observe: <c>ram</c>, <c>pc</c>, <c>sleeping</c>, <c>resumed</c>, <c>rtcTicks</c>,
/// <c>nonblack</c> (non-black pixels), or the <c>video</c>, <c>machine</c>, <c>audio</c> and <c>flash</c> hashes.
/// </param>
/// <param name="Expected">The expected value, as text.</param>
/// <param name="Address">The RAM word address for <c>ram</c>.</param>
/// <param name="Operator"><c>eq</c> or <c>ne</c>, and for numeric kinds also <c>ge</c> or <c>le</c>.</param>
public sealed record ScenarioAssertion(int Frame, string Kind, string Expected, string? Address = null, string Operator = "eq");
