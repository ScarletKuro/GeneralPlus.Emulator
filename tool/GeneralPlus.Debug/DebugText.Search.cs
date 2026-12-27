// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using GeneralPlus.Diagnostics.Debugging;

namespace GeneralPlus.Debug;

internal sealed partial class DebugText
{
    // Longer lists say only that the search needs another step.
    private const int ListedMatches = 40;

    /// <summary>How many words a search has kept, and the first of them.</summary>
    public string Search(MemorySearch search)
    {
        var text = new StringBuilder(Invariant($"search {search.Count} words left"));
        foreach (MemoryMatch match in search.Matches().Take(ListedMatches))
        {
            text.Append(Invariant($"\n[{labels.Data(match.Address)}] = {Word(match.Now)} ({match.Now})"));
            text.Append(match.Before == match.Now ? "" : Invariant($", was {Word(match.Before)} ({match.Before}) at the last search"));
        }
        text.Append(search.Count > ListedMatches ? Invariant($"\nand {search.Count - ListedMatches} more") : "");
        return text.ToString();
    }
}
