// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Diagnostics.Disassembly;

namespace GeneralPlus.Diagnostics.Code;

/// <summary>
/// Collects the code a game runs. Games load code over code that ran before, so what memory
/// holds at the end is not enough: each content of a page that ran is kept, along with the pages
/// around it at the time.
/// </summary>
public sealed class CodeRecorder
{
    // Pages looked at on each side of one that was replaced: loaded code is far smaller.
    private const int Reach = 0x100;
    // Pages a function is taken to fill at most.
    private const int LongestFunction = 4;

    private readonly CodePage?[] _current = new CodePage?[(UnspArchitecture.ProgramCounterMask + 1) / CodePage.Size];
    private readonly Dictionary<uint, List<CodePage>> _pages = [];
    // By the pages in it that ran.
    private readonly Dictionary<string, (int Time, CodePage[] Pages)> _neighbours = [];
    private (CodePage Page, int Offset)? _flow;
    private string? _interrupt;
    private int _pageCount;
    private int _time;

    /// <summary>The number of different instructions that ran.</summary>
    public int Instructions { get; private set; }

    internal IEnumerable<CodePage> Pages => _pages.Values.SelectMany(pages => pages);

    /// <summary>Runs of adjacent pages that were in memory together, before one of them was replaced; the latest first.</summary>
    internal IEnumerable<CodePage[]> Neighbours => _neighbours.Values.OrderByDescending(run => run.Time).Select(run => run.Pages);

    /// <summary>Records the instruction about to run.</summary>
    public void BeforeInstruction(IMachine machine, uint address)
    {
        if (_interrupt is not null || _flow is not null)
        {
            NoticeReplacements(machine, address);
        }
        CodePage page = Find(machine, address);
        int offset = Offset(address);
        if (_interrupt is not null)
        {
            page.Entries[offset] = _interrupt;
        }
        else if (_flow is { } flow)
        {
            CodeFlowKind kind = flow.Page.KindAt(flow.Offset);
            int first = (int)(address / CodePage.Size);
            flow.Page.AddFlow(flow.Offset, offset, kind, _current.AsSpan(first, Math.Min(LongestFunction, _current.Length - first)));
            if (kind is CodeFlowKind.Call or CodeFlowKind.CalculatedCall)
            {
                page.Entries.TryAdd(offset, null);
            }
        }
        _interrupt = null;
        _flow = page.KindAt(offset) == CodeFlowKind.None ? null : (page, offset);
    }

    /// <summary>The next instruction starts the handler of an interrupt.</summary>
    public void Interrupted(string name)
    {
        _interrupt = name;
    }

    /// <summary>The next instruction does not follow from the last one, as after a return to a bookmark.</summary>
    public void Break()
    {
        _flow = null;
        _interrupt = null;
    }

    /// <summary>Notes the pages in memory now, as before a replacement.</summary>
    internal void Finish()
    {
        for (int index = 0; index < _current.Length; index++)
        {
            if (_current[index] is not null && (index == 0 || _current[index - 1] is null))
            {
                int end = index;
                while (end < _current.Length && _current[end] is not null)
                {
                    end++;
                }
                Keep(index, end);
            }
        }
    }

    /// <summary>
    /// Different functions often start alike, so the first instruction does not tell whether the code
    /// entered is still the same: checks all that ran in its page and the pages after it,
    /// and notes those not seen yet.
    /// </summary>
    private void NoticeReplacements(IMachine machine, uint address)
    {
        int first = (int)(address / CodePage.Size);
        int end = Math.Min(first + LongestFunction, _current.Length);
        for (int index = first; index < end; index++)
        {
            if (_current[index] is not { } page || page.Ran && !page.Matches(machine.Peek))
            {
                Load(machine, (uint)index * CodePage.Size);
            }
        }
    }

    private CodePage Find(IMachine machine, uint address)
    {
        int offset = Offset(address);
        CodePage? page = _current[address / CodePage.Size];
        int length = page?.LengthAt(offset) ?? 0;
        if (page is not null && length != 0 && Unchanged(machine, address, length))
        {
            return page;
        }

        DisassembledInstruction instruction = UnspDisassembler.Decode(address, machine.Peek);
        length = instruction.Words.Length;
        for (int index = length - 1; index > 0; index--)
        {
            uint word = Wrap(address + (uint)index);
            Load(machine, word).MarkContinuation(Offset(word));
        }
        page = Load(machine, address);
        if (page.LengthAt(offset) == 0)
        {
            Instructions++;
        }
        page.MarkInstruction(offset, length, KindOf(instruction));
        // Branches that never run can lead out of the pages that do.
        LoadBeside(machine, address - CodePage.Size);
        LoadBeside(machine, address + CodePage.Size);
        return page;
    }

    private void LoadBeside(IMachine machine, uint address)
    {
        address = Wrap(address);
        if (_current[address / CodePage.Size] is not { Ran: true })
        {
            Load(machine, address);
        }
    }

    private bool Unchanged(IMachine machine, uint address, int length)
    {
        for (int index = 0; index < length; index++)
        {
            uint word = Wrap(address + (uint)index);
            if (_current[word / CodePage.Size] is not { } page || page.Words[Offset(word)] != machine.Peek(word))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The page as memory holds it now: the current one if its code is still there, one seen before, or a new one.</summary>
    private CodePage Load(IMachine machine, uint address)
    {
        int index = (int)(address / CodePage.Size);
        CodePage? page = _current[index];
        if (page is null || page.Ran && !page.Matches(machine.Peek))
        {
            if (page is not null)
            {
                Replace(machine, index);
            }
            uint start = (uint)index * CodePage.Size;
            if (!_pages.TryGetValue(start, out List<CodePage>? seen))
            {
                _pages[start] = seen = [];
            }
            page = seen.Find(candidate => candidate.Matches(machine.Peek));
            if (page is null)
            {
                page = new CodePage(_pageCount++, start);
                seen.Add(page);
            }
            _current[index] = page;
        }
        // The parts that did not run yet may have been loaded since.
        page.Copy(machine.Peek);
        return page;
    }

    /// <summary>Keeps the neighbourhood of a replaced page, then forgets the pages replaced with it.</summary>
    private void Replace(IMachine machine, int index)
    {
        int first = index;
        while (first > 0 && index - first < Reach && _current[first - 1] is not null)
        {
            first--;
        }
        int end = index + 1;
        while (end < _current.Length && end - index < Reach && _current[end] is not null)
        {
            end++;
        }
        Keep(first, end);
        for (int near = first; near < end; near++)
        {
            if (_current[near] is { } page && !page.Matches(machine.Peek))
            {
                _current[near] = null;
            }
        }
    }

    private void Keep(int first, int end)
    {
        CodePage[] run = [.. _current[first..end].OfType<CodePage>()];
        _neighbours[string.Join(' ', run.Where(page => page.Ran).Select(page => page.Id))] = (_time++, run);
    }

    private static CodeFlowKind KindOf(DisassembledInstruction instruction)
    {
        string text = instruction.Text;
        if (text.StartsWith("call", StringComparison.Ordinal))
        {
            return instruction.Target is null ? CodeFlowKind.CalculatedCall : CodeFlowKind.Call;
        }
        if (text.StartsWith("goto", StringComparison.Ordinal) && instruction.Target is not null)
        {
            return CodeFlowKind.Jump;
        }
        bool calculated = instruction.Target is null
            && (text.StartsWith("goto", StringComparison.Ordinal) || text.StartsWith("pc ", StringComparison.Ordinal));
        return calculated ? CodeFlowKind.CalculatedJump : CodeFlowKind.None;
    }

    private static int Offset(uint address) => (int)(address % CodePage.Size);

    private static uint Wrap(uint address) => address & UnspArchitecture.ProgramCounterMask;
}
