// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>A call or jump that ran, from a place in one page.</summary>
/// <param name="From">The offset of the instruction in its page.</param>
/// <param name="To">The offset it went to, in the first page of <paramref name="Context"/>.</param>
/// <param name="Kind">What the instruction is.</param>
/// <param name="Context">
/// The page it went to and those after it, as they were then: what it went to can continue there, and
/// can be a different function although its first page is the same.
/// </param>
internal sealed record CodeFlow(int From, int To, CodeFlowKind Kind, CodePage[] Context)
{
    public CodePage Target => Context[0];

    public uint Address => Target.Start + (uint)To;
}
