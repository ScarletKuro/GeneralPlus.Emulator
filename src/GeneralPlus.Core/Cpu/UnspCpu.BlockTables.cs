// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// What the tables of decoded blocks hold since they were last emptied. Programs that run from
/// RAM change their own code, some of them hundreds of times a frame, with a handful of blocks
/// decoded in between: emptying only the filled entries is then far less work than all of them.
/// </summary>
public sealed partial class UnspCpu
{
    // With more entries than this, whole tables are emptied.
    private const int ListedEntries = 2048;

    private readonly List<(DecodedBlock?[] Recent, DecodedBlock?[] Older, int Set)> _filledSets = new(ListedEntries);
    private readonly List<int> _filledCodeWords = new(ListedEntries);

    private void NoteFilledSet(int set)
    {
        if (_filledSets.Count < ListedEntries)
        {
            _filledSets.Add((_blockCache, _olderBlocks, set));
        }
    }

    private void NoteFilledCodeWords(int index)
    {
        if (_filledCodeWords.Count < ListedEntries)
        {
            _filledCodeWords.Add(index);
        }
    }

    private void EmptyBlockTables()
    {
        if (_filledSets.Count < ListedEntries)
        {
            foreach ((DecodedBlock?[] recent, DecodedBlock?[] older, int set) in _filledSets)
            {
                recent[set] = null;
                older[set] = null;
            }
        }
        else
        {
            Array.Clear(_blockCache);
            Array.Clear(_olderBlocks);
            foreach (CodeBank bank in _codeBanks)
            {
                if (bank != _codeBank)
                {
                    Array.Clear(bank.Recent);
                    Array.Clear(bank.Older);
                }
            }
        }
        _filledSets.Clear();
    }

    private void EmptyCodeWords(ulong[] words)
    {
        if (_filledCodeWords.Count < ListedEntries)
        {
            foreach (int index in _filledCodeWords)
            {
                words[index] = 0;
            }
        }
        else
        {
            Array.Clear(words);
        }
        _filledCodeWords.Clear();
    }
}
