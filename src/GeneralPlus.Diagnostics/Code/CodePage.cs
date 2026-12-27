// SPDX-License-Identifier: GPL-2.0-or-later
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
    private readonly CodeFlowKind[] _kinds = new CodeFlowKind[Size];
    // By where they start, where they go and the page there.
    private readonly Dictionary<(int From, int To, int Page), List<CodeFlow>> _flows = [];

    /// <summary>A number that tells pages with the same address apart.</summary>
    public int Id { get; } = id;

    public uint Start { get; } = start;

    /// <summary>Whether any of it ran; a page that did not is kept for the code beside it.</summary>
    public bool Ran { get; private set; }

    public ushort[] Words { get; } = new ushort[Size];

    /// <summary>Where calls and interrupts entered, with the interrupt's name or null.</summary>
    public SortedDictionary<int, string?> Entries { get; } = [];

    public IEnumerable<CodeFlow> Flows => _flows.Values.SelectMany(flows => flows);

    /// <summary>Notes a call or jump from an offset; <paramref name="context"/> as in <see cref="CodeFlow"/>.</summary>
    public void AddFlow(int from, int to, CodeFlowKind kind, ReadOnlySpan<CodePage?> context)
    {
        if (!_flows.TryGetValue((from, to, context[0]!.Id), out List<CodeFlow>? known))
        {
            _flows[(from, to, context[0]!.Id)] = known = [];
        }
        foreach (CodeFlow flow in known)
        {
            if (context.SequenceEqual(flow.Context))
            {
                return;
            }
        }
        known.Add(new CodeFlow(from, to, kind, [.. context.ToArray().OfType<CodePage>()]));
    }

    /// <summary>The length of the instruction that ran from a word; 0 when none did.</summary>
    public int LengthAt(int offset) => _marks[offset] == Continuation ? 0 : _marks[offset];

    public CodeFlowKind KindAt(int offset) => _kinds[offset];

    public bool RanAt(int offset) => _marks[offset] != 0;

    public void MarkInstruction(int offset, int length, CodeFlowKind kind)
    {
        Ran = true;
        _marks[offset] = (byte)length;
        _kinds[offset] = kind;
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
