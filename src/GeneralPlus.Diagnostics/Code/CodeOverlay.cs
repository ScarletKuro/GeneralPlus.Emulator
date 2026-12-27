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
    // Pages looked at for the start of a function that was replaced further on.
    private const int LongestFunction = 4;

    /// <summary>
    /// Finds the replaced code in what the recorder kept. An overlay starts and ends at a function where
    /// one is known, so that no function is cut in two.
    /// </summary>
    public static List<CodeOverlay> Find(IEnumerable<CodePage[]> neighbours, IReadOnlySet<CodePage> remaining, Func<uint, ushort> peek)
    {
        List<CodePage[]> runs = [.. neighbours.SelectMany(run => Split(run, remaining)).OrderByDescending(run => run.Length)];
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

    /// <summary>The replaced pages of a run, each group with the start of the function it begins in and the page after it.</summary>
    public static IEnumerable<CodePage[]> Split(CodePage[] run, IReadOnlySet<CodePage> remaining)
    {
        int index = 0;
        while (index < run.Length)
        {
            if (Stayed(run[index], remaining))
            {
                index++;
                continue;
            }
            int first = FirstWith(run, index, remaining);
            int end = index;
            // A single page that stayed does not separate two that were replaced.
            while (end < run.Length && (!Stayed(run[end], remaining) || end + 1 < run.Length && !Stayed(run[end + 1], remaining)))
            {
                end++;
            }
            yield return run[first..Math.Min(end + 1, run.Length)];
            index = end;
        }
    }

    private static int FirstWith(CodePage[] run, int replaced, IReadOnlySet<CodePage> remaining)
    {
        for (int first = replaced - 1; first >= Math.Max(replaced - LongestFunction, 0) && run[first].Ran && Stayed(run[first], remaining); first--)
        {
            if (run[first].Entries.Count > 0)
            {
                return first;
            }
        }
        return Math.Max(replaced - 1, 0);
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
        uint changed = Replaced(run[^2], peek).DefaultIfEmpty(run[^1].Start - 1).Last();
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
