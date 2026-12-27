// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>A call or jump that ran, from a place in one page.</summary>
/// <param name="From">The offset of the instruction in its page.</param>
/// <param name="Target">The page it went to.</param>
/// <param name="To">The offset it went to.</param>
/// <param name="Context">What the call, or the function with the jump, ran through.</param>
internal sealed record CodeFlow(int From, CodePage Target, int To, CodeContext Context)
{
    public uint Address => Target.Start + (uint)To;
}
