// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>
/// The pages a call ran through until it returned, without those of the calls it made. They tell versions
/// of a function apart that start in the same page and differ further on.
/// </summary>
/// <param name="target">The page it entered.</param>
/// <param name="to">The offset it entered at.</param>
internal sealed class CodeContext(CodePage target, int to)
{
    private readonly Dictionary<uint, CodePage> _pages = new() { [target.Start] = target };

    public CodePage Target { get; } = target;

    public int To { get; } = to;

    public bool Contains(CodePage page) => _pages.TryGetValue(page.Start, out CodePage? known) && known == page;

    /// <summary>Adds a page; false when another content of the same place is here already.</summary>
    public bool TryAdd(CodePage page) => _pages.TryAdd(page.Start, page) || _pages[page.Start] == page;

    /// <summary>Takes over the pages of another call of the same function; false when they are of another version.</summary>
    public bool TryMerge(CodeContext other)
    {
        if (other.To != To || other._pages.Any(page => _pages.TryGetValue(page.Key, out CodePage? known) && known != page.Value))
        {
            return false;
        }
        foreach ((uint start, CodePage page) in other._pages)
        {
            _pages.TryAdd(start, page);
        }
        return true;
    }
}
