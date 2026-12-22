// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// A map from the data addresses a loop iteration can access to values,
/// cleared in constant time.
/// </summary>
/// <remarks>
/// Loop fast-forward records and analyses an iteration at every edge it
/// skips to, many times per frame. A dictionary would allocate as it grows
/// and zero its whole capacity on every clear; here each entry carries the
/// generation that wrote it, and clearing starts a new generation. Internal RAM
/// and registers, which nearly every access reaches, are one flat array. Higher
/// addresses are allocated in pages on their first write, because a chip with
/// external RAM can write millions of them while its loops write a few.
/// </remarks>
/// <typeparam name="T">The value stored per address.</typeparam>
internal sealed partial class LoopAddressMap<T>
{
    // One page covers internal RAM and the registers.
    private const int PageBits = 15;
    private const int PageSize = 1 << PageBits;
    private const uint PageMask = PageSize - 1;

    private readonly Entry[] _low;
    private readonly Entry[]?[] _pages;
    // What a lookup in a page without entries finds: no generation is zero.
    private Entry _absent;
    private readonly List<uint> _addresses = new();
    private uint _generation = 1;

    /// <summary>Creates an empty map.</summary>
    /// <param name="size">One past the highest address the map holds.</param>
    public LoopAddressMap(uint size)
    {
        _low = new Entry[Math.Min(size, PageSize)];
        _pages = size > PageSize ? new Entry[(size + PageMask) >> PageBits][] : [];
    }

    /// <summary>The addresses holding a value, in the order they were added.</summary>
    public ReadOnlySpan<uint> Addresses => CollectionsMarshal.AsSpan(_addresses);

    public void Clear()
    {
        _addresses.Clear();
        _generation++;
        if (_generation == 0)
        {
            // After four billion clears, old generations could match again.
            Array.Clear(_low);
            Array.Clear(_pages);
            _generation = 1;
        }
    }

    public bool ContainsKey(uint address)
    {
        return Find(address).Generation == _generation;
    }

    public bool TryGetValue(uint address, [MaybeNullWhen(false)] out T value)
    {
        ref Entry entry = ref Find(address);
        if (entry.Generation == _generation)
        {
            value = entry.Value;
            return true;
        }
        value = default;
        return false;
    }

    /// <summary>Adds a value for an address that has none; returns false and keeps the old value otherwise.</summary>
    public bool TryAdd(uint address, T value)
    {
        ref Entry entry = ref EntryAt(address);
        if (entry.Generation == _generation)
        {
            return false;
        }
        entry = new Entry(_generation, value);
        _addresses.Add(address);
        return true;
    }

    /// <summary>Sets the value of an address, adding it if it has none.</summary>
    public void Set(uint address, T value)
    {
        ref Entry entry = ref EntryAt(address);
        if (entry.Generation != _generation)
        {
            _addresses.Add(address);
        }
        entry = new Entry(_generation, value);
    }

    /// <summary>The entry to read for an address.</summary>
    private ref Entry Find(uint address)
    {
        if (address < (uint)_low.Length)
        {
            return ref _low[address];
        }
        if (_pages[address >> PageBits] is { } page)
        {
            return ref page[address & PageMask];
        }
        return ref _absent;
    }

    /// <summary>The entry to write for an address, allocating its page if needed.</summary>
    private ref Entry EntryAt(uint address)
    {
        if (address < (uint)_low.Length)
        {
            return ref _low[address];
        }
        Entry[] page = _pages[address >> PageBits] ??= new Entry[PageSize];
        return ref page[address & PageMask];
    }
}
