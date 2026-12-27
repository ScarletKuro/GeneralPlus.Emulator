// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>
/// Finds where a game keeps a value by how it changes: each search keeps the words that fit and
/// remembers their values for the next one.
/// </summary>
/// <param name="machine">The machine to search; searching does not change it.</param>
public sealed class MemorySearch(IMachine machine)
{
    private IMachine _machine = machine;
    private const long AddressSpace = UnspArchitecture.ProgramCounterMask + 1L;
    private readonly Stack<(uint[] Addresses, ushort[] Values)> _steps = new();

    /// <summary>Whether a search has started.</summary>
    public bool Started => _steps.Count > 0;

    /// <summary>Words still in the search.</summary>
    public int Count => Current.Addresses.Length;

    private (uint[] Addresses, ushort[] Values) Current => Started
        ? _steps.Peek()
        : throw new InvalidOperationException("No memory search runs; search start begins one.");

    /// <summary>Starts over with every word of the chip's internal RAM.</summary>
    public void Start() => Start(0, checked((int)_machine.Cpu.Layout.RamEnd));

    /// <summary>Starts over with every word of a range.</summary>
    /// <param name="address">Its first word address.</param>
    /// <param name="words">Its length.</param>
    public void Start(uint address, int words)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(words, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(address + (long)words, AddressSpace, nameof(words));
        var addresses = new uint[words];
        for (int i = 0; i < words; i++)
        {
            addresses[i] = address + (uint)i;
        }
        _steps.Clear();
        _steps.Push((addresses, Read(addresses)));
    }

    /// <summary>Keeps the words that fit.</summary>
    /// <param name="fits">Told a word's value at the last search and now.</param>
    public void Keep(Func<ushort, ushort, bool> fits)
    {
        ArgumentNullException.ThrowIfNull(fits);
        MemoryMatch[] kept = [.. Matches().Where(match => fits(match.Before, match.Now))];
        _steps.Push(([.. kept.Select(match => match.Address)], [.. kept.Select(match => match.Now)]));
    }

    /// <summary>Searches on in another machine, such as the same game at another moment, against the values kept so far.</summary>
    /// <param name="machine">The machine to search from now on.</param>
    public void ContinueOn(IMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
    }

    /// <summary>Takes back the last <see cref="Keep"/>, with the values it compared to.</summary>
    /// <exception cref="InvalidOperationException">There is none.</exception>
    public void Undo()
    {
        if (_steps.Count < 2)
        {
            throw new InvalidOperationException("There is no search to undo.");
        }
        _steps.Pop();
    }

    /// <summary>The words still in the search, by address.</summary>
    public IEnumerable<MemoryMatch> Matches()
    {
        (uint[] addresses, ushort[] values) = Current;
        return addresses.Select((address, i) => new MemoryMatch(address, values[i], _machine.Peek(address)));
    }

    /// <summary>
    /// How far a value moved, as firmware counts in words: from 0 to 0xffff is one down, whether the
    /// game reads that as -1 or as 65535.
    /// </summary>
    public static int Change(ushort before, ushort now) => (short)(now - before);

    private ushort[] Read(uint[] addresses) => [.. addresses.Select(_machine.Peek)];
}
