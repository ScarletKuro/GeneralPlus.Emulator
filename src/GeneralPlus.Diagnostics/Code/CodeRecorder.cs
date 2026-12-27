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

    private readonly CodePage?[] _current = new CodePage?[(UnspArchitecture.ProgramCounterMask + 1) / CodePage.Size];
    private readonly Dictionary<uint, List<CodePage>> _pages = [];
    // By the pages in it that ran.
    private readonly Dictionary<string, (int Time, CodePage[] Pages)> _neighbours = [];
    private readonly Stack<CodeFrame> _frames = new();
    private (CodePage Page, int Offset)? _flow;
    private CodePage? _page;
    private string? _interrupt;
    private int _pageCount;
    private int _time;

    /// <summary>The number of different instructions that ran.</summary>
    public int Instructions { get; private set; }

    internal IEnumerable<CodePage> Pages => _pages.Values.SelectMany(pages => pages);

    /// <summary>Runs of adjacent pages that were in memory together, before one of them was replaced; the latest first.</summary>
    internal IEnumerable<CodePage[]> Neighbours => _neighbours.Values.OrderByDescending(run => run.Time).Select(run => run.Pages);

    internal IEnumerable<CodeContext> Contexts => Pages.SelectMany(page => page.Contexts);

    /// <summary>Records the instruction about to run.</summary>
    public void BeforeInstruction(IMachine machine, uint address)
    {
        ArgumentNullException.ThrowIfNull(machine);
        uint stackPointer = machine.Cpu.State.Registers[0];
        bool entered = CloseReturned(stackPointer) || _interrupt is not null || _flow is not null
            || _page is null || address - _page.Start >= CodePage.Size;
        if (entered && _current[address / CodePage.Size] is { Ran: true } known && !known.Matches(machine.PeekInstruction))
        {
            // Different functions often start alike: the first instruction would not tell.
            Load(machine, address);
        }
        CodePage page = Find(machine, address);
        int offset = Offset(address);
        Follow(page, offset, stackPointer, entered);
        VisitContinuation(page, offset);
        _page = page;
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
        CloseFrames();
        _flow = null;
        _interrupt = null;
    }

    /// <summary>Notes the pages in memory now, as before a replacement.</summary>
    internal void Finish()
    {
        CloseFrames();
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

    /// <summary>Notes how execution got to an instruction, and its page in the function that runs.</summary>
    private void Follow(CodePage page, int offset, uint stackPointer, bool entered)
    {
        bool isCall = _flow is { } flow && flow.Page.KindAt(flow.Offset) is CodeFlowKind.Call or CodeFlowKind.CalculatedCall;
        if (_interrupt is not null || isCall)
        {
            page.Entries[offset] = _interrupt ?? page.Entries.GetValueOrDefault(offset);
            // Calls that were left without a return.
            while (_frames.Count > 1 && _frames.Peek().StackPointer <= stackPointer)
            {
                _frames.Pop().Close();
            }
            _frames.Push(new CodeFrame(stackPointer, new CodeContext(page, offset), _interrupt is null ? _flow : null));
            return;
        }
        if (_frames.Count == 0)
        {
            _frames.Push(new CodeFrame(uint.MaxValue, new CodeContext(page, offset), null));
        }
        if (entered || page != _page)
        {
            _frames.Peek().Visit(page, offset);
        }
        if (_flow is { } jump)
        {
            _frames.Peek().Jump(jump, page, offset);
        }
    }

    /// <summary>Notes the next page in the function when the instruction ends there: execution may never get to it.</summary>
    private void VisitContinuation(CodePage page, int offset)
    {
        if (offset + page.LengthAt(offset) > CodePage.Size
            && _current[Wrap(page.Start + CodePage.Size) / CodePage.Size] is { } next)
        {
            _frames.Peek().Visit(next, 0);
        }
    }

    /// <summary>Closes the calls that returned; whether there were any.</summary>
    private bool CloseReturned(uint stackPointer)
    {
        bool closed = false;
        while (_frames.Count > 0 && stackPointer > _frames.Peek().StackPointer)
        {
            _frames.Pop().Close();
            closed = true;
        }
        return closed;
    }

    private void CloseFrames()
    {
        while (_frames.TryPop(out CodeFrame? frame))
        {
            frame.Close();
        }
        _page = null;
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

        DisassembledInstruction instruction = UnspDisassembler.Decode(address, machine.PeekInstruction);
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
            if (_current[word / CodePage.Size] is not { } page || page.Words[Offset(word)] != machine.PeekInstruction(word))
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
        if (page is null || page.Ran && !page.Matches(machine.PeekInstruction))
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
            page = seen.Find(candidate => candidate.Matches(machine.PeekInstruction));
            if (page is null)
            {
                page = new CodePage(_pageCount++, start);
                seen.Add(page);
            }
            _current[index] = page;
        }
        // The parts that did not run yet may have been loaded since.
        page.Copy(machine.PeekInstruction);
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
            if (_current[near] is { } page && !page.Matches(machine.PeekInstruction))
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
