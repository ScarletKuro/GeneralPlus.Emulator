// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>A call or interrupt that has not returned.</summary>
/// <param name="stackPointer">The stack pointer at its first instruction; it is higher after the return.</param>
/// <param name="context">What it ran through.</param>
/// <param name="caller">The call instruction; null for an interrupt and for where the recording started.</param>
internal sealed class CodeFrame(uint stackPointer, CodeContext context, (CodePage Page, int Offset)? caller)
{
    private readonly HashSet<(CodePage From, int FromOffset, CodePage Target, int To)> _jumps = [];

    public uint StackPointer { get; } = stackPointer;

    /// <summary>Notes the page of the instruction about to run.</summary>
    public void Visit(CodePage page, int offset)
    {
        if (context.TryAdd(page))
        {
            return;
        }
        // Code it ran was replaced before it returned: from here on it is another version.
        Close();
        if (page.Start == context.Target.Start)
        {
            context = new CodeContext(page, offset);
            caller = null;
        }
        else
        {
            context = new CodeContext(context.Target, context.To);
            context.TryAdd(page);
        }
    }

    public void Jump((CodePage Page, int Offset) from, CodePage target, int to)
    {
        _jumps.Add((from.Page, from.Offset, target, to));
    }

    /// <summary>Gives the call and the jumps in it to the pages they are in.</summary>
    public void Close()
    {
        CodeContext settled = context.Target.Settle(context);
        caller?.Page.Flows.Add(new CodeFlow(caller.Value.Offset, settled.Target, settled.To, settled));
        foreach ((CodePage from, int fromOffset, CodePage target, int to) in _jumps)
        {
            from.Flows.Add(new CodeFlow(fromOffset, target, to, settled));
        }
        _jumps.Clear();
    }
}
