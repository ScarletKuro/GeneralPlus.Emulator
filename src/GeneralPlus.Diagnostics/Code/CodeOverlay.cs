// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.Diagnostics.Code;

/// <summary>Adjacent pages of code that ran together and are not all in memory at the end.</summary>
/// <param name="Name">A unique name.</param>
/// <param name="Pages">The pages, by address.</param>
/// <param name="Start">The first word address, inside the first page.</param>
/// <param name="End">The word address after the last one, inside or after the last page.</param>
internal sealed record CodeOverlay(string Name, CodePage[] Pages, uint Start, uint End)
{
    /// <summary>
    /// Finds the replaced code in what the recorder kept. An overlay starts and ends at a function where
    /// one is known, so that no function is cut in two.
    /// </summary>
    public static List<CodeOverlay> Find(IEnumerable<CodePage[]> neighbours, IReadOnlyList<CodeContext> contexts,
        IReadOnlySet<CodePage> remaining, Func<uint, ushort> peek)
    {
        List<CodePage[]> runs = [.. neighbours.SelectMany(run => Split(run, contexts, remaining)).OrderByDescending(run => run.Length)];
        var kept = new List<CodePage[]>();
        foreach (CodePage[] run in runs)
        {
            if (!kept.Exists(longer => run.Where(page => page.Ran).All(longer.Contains)))
            {
                kept.Add(run);
            }
        }

        var overlays = new List<CodeOverlay>();
        foreach (IGrouping<uint, CodePage[]> place in kept.GroupBy(run => run[0].Start).OrderBy(group => group.Key))
        {
            foreach (CodePage[] run in place.OrderBy(run => run[0].Id))
            {
                uint start = StartOf(run, remaining, peek);
                string name = string.Create(CultureInfo.InvariantCulture, $"overlay_{overlays.Count + 1}_{start:x6}");
                overlays.Add(new CodeOverlay(name, run, start, EndOf(run, remaining, peek)));
            }
        }
        return overlays;
    }

    /// <summary>
    /// The replaced pages of a run, each group with the page before and after it and the rest of the
    /// functions that ran through it.
    /// </summary>
    public static IEnumerable<CodePage[]> Split(CodePage[] run, IReadOnlyList<CodeContext> contexts, IReadOnlySet<CodePage> remaining)
    {
        var groups = new List<(int First, int Last)>();
        for (int index = 0; index < run.Length; index++)
        {
            if (Stayed(run[index], remaining))
            {
                continue;
            }
            (int first, int last) = Extent(run, index, contexts);
            while (groups.Count > 0 && groups[^1].Last >= first)
            {
                first = Math.Min(first, groups[^1].First);
                last = Math.Max(last, groups[^1].Last);
                groups.RemoveAt(groups.Count - 1);
            }
            groups.Add((first, last));
        }
        return groups.Select(group => run[group.First..(group.Last + 1)]);
    }

    private static (int First, int Last) Extent(CodePage[] run, int replaced, IReadOnlyList<CodeContext> contexts)
    {
        int first = Math.Max(replaced - 1, 0);
        int last = Math.Min(replaced + 1, run.Length - 1);
        foreach (CodeContext context in contexts.Where(context => context.Contains(run[replaced])))
        {
            // Up to code of other functions; pages that did not run are parts it skipped.
            int start = replaced;
            while (start > 0 && run[start].Start > context.Target.Start && (context.Contains(run[start - 1]) || !run[start - 1].Ran))
            {
                start--;
            }
            if (run[start] == context.Target)
            {
                first = Math.Min(first, start);
            }
            for (int end = replaced + 1; end < run.Length && (context.Contains(run[end]) || !run[end].Ran); end++)
            {
                last = context.Contains(run[end]) ? Math.Max(last, end) : last;
            }
        }
        return (first, last);
    }

    private static uint StartOf(CodePage[] run, IReadOnlySet<CodePage> remaining, Func<uint, ushort> peek)
    {
        if (!Stayed(run[0], remaining))
        {
            return run[0].Start;
        }
        // The replaced code may start in the middle of its first page, after functions that stayed.
        CodePage replaced = Array.Find(run, page => !Stayed(page, remaining))!;
        uint changed = Replaced(replaced, peek).DefaultIfEmpty(replaced.Start).First();
        return Entries(run).Where(entry => entry <= changed).DefaultIfEmpty(run[0].Start).Max();
    }

    private static uint EndOf(CodePage[] run, IReadOnlySet<CodePage> remaining, Func<uint, ushort> peek)
    {
        uint end = run[^1].Start + CodePage.Size;
        if (!Stayed(run[^1], remaining))
        {
            return end;
        }
        CodePage replaced = Array.FindLast(run, page => !Stayed(page, remaining))!;
        uint changed = Replaced(replaced, peek).DefaultIfEmpty(replaced.Start + CodePage.Size - 1).Last();
        return Entries(run).Where(entry => entry > changed).DefaultIfEmpty(end).Min();
    }

    private static bool Stayed(CodePage page, IReadOnlySet<CodePage> remaining) => !page.Ran || remaining.Contains(page);

    private static IEnumerable<uint> Entries(CodePage[] run)
    {
        return run.SelectMany(page => page.Entries.Keys.Select(offset => page.Start + (uint)offset));
    }

    private static IEnumerable<uint> Replaced(CodePage page, Func<uint, ushort> peek)
    {
        return Enumerable.Range(0, CodePage.Size)
            .Where(offset => page.RanAt(offset) && page.Words[offset] != peek(page.Start + (uint)offset))
            .Select(offset => page.Start + (uint)offset);
    }

    public bool Contains(CodePage page, int offset)
    {
        return Contains(page.Start + (uint)offset) && Array.IndexOf(Pages, page) >= 0;
    }

    /// <summary>Whether it has something at an address, whichever code that is.</summary>
    public bool Contains(uint address) => address >= Start && address < End;
}
