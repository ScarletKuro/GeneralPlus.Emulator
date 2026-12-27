// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Disassembly;

namespace GeneralPlus.Diagnostics.Code;

/// <summary>
/// One content of a small page of memory that code ran from. A page has several when the game
/// loads different code to the same place.
/// </summary>
internal sealed class CodePage(int id, uint start)
{
    public const int Size = 0x100;

    /// <summary>The mark of a word that continues an instruction.</summary>
    private const byte Continuation = 0xff;

    // For each word: 0 when it did not run, an instruction's length at its first word, or Continuation.
    private readonly byte[] _marks = new byte[Size];
    private readonly InstructionFlow[] _instructionFlows = new InstructionFlow[Size];
    private readonly List<CodeContext> _contexts = [];

    /// <summary>A number that tells pages with the same address apart.</summary>
    public int Id { get; } = id;

    public uint Start { get; } = start;

    /// <summary>Whether any of it ran; a page that did not is kept for the code beside it.</summary>
    public bool Ran { get; private set; }

    public ushort[] Words { get; } = new ushort[Size];

    /// <summary>Where calls and interrupts entered, with the interrupt's name or null.</summary>
    public SortedDictionary<int, string?> Entries { get; } = [];

    public HashSet<CodeFlow> Flows { get; } = [];

    /// <summary>What the calls and interrupts that entered here ran through, one for each version seen.</summary>
    public IReadOnlyList<CodeContext> Contexts => _contexts;

    /// <summary>Joins what a call ran through with earlier calls of the same version, the latest first.</summary>
    public CodeContext Settle(CodeContext context)
    {
        for (int index = _contexts.Count - 1; index >= 0; index--)
        {
            if (_contexts[index] == context || _contexts[index].TryMerge(context))
            {
                return _contexts[index];
            }
        }
        _contexts.Add(context);
        return context;
    }

    /// <summary>The length of the instruction that ran from a word; 0 when none did.</summary>
    public int LengthAt(int offset) => _marks[offset] == Continuation ? 0 : _marks[offset];

    public InstructionFlow FlowAt(int offset) => _instructionFlows[offset];

    public bool RanAt(int offset) => _marks[offset] != 0;

    public void MarkInstruction(int offset, int length, InstructionFlow flow)
    {
        Ran = true;
        _marks[offset] = (byte)length;
        _instructionFlows[offset] = flow;
    }

    public void MarkContinuation(int offset)
    {
        Ran = true;
        if (_marks[offset] == 0)
        {
            _marks[offset] = Continuation;
        }
    }

    /// <summary>
    /// Whether memory still holds the code that ran; the data between it may have changed. Of a page
    /// that did not run, everything counts.
    /// </summary>
    public bool Matches(Func<uint, ushort> peek)
    {
        for (int offset = 0; offset < Size; offset++)
        {
            if ((_marks[offset] != 0 || !Ran) && Words[offset] != peek(Start + (uint)offset))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Takes over what memory holds now.</summary>
    public void Copy(Func<uint, ushort> peek)
    {
        for (int offset = 0; offset < Size; offset++)
        {
            Words[offset] = peek(Start + (uint)offset);
        }
    }
}
