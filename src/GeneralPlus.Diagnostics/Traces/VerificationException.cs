// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Traces;

/// <summary>A run differed from its baseline, or an assertion failed; tools exit 2.</summary>
/// <param name="message">What differed, and at which frame or second.</param>
public sealed class VerificationException(string message) : Exception(message);
