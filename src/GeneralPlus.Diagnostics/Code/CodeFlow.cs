// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>A call or calculated jump that ran, from a place in one page.</summary>
internal readonly record struct CodeFlow(int From, CodePage Target, int To, CodeFlowKind Kind);
