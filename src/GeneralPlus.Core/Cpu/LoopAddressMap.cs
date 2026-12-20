// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// A map from the data addresses a loop iteration can access (RAM and
/// hardware registers, below the boot ROM) to values, cleared in constant time.
/// </summary>
/// <remarks>
/// Loop fast-forward records and analyses an iteration at every edge it
/// skips to, many times per frame. A dictionary would allocate as it grows
/// and zero its whole capacity on every clear; here each entry carries the
/// generation that wrote it, and clearing starts a new generation.
/// </remarks>
/// <typeparam name="T">The value stored per address.</typeparam>
internal sealed partial class LoopAddressMap<T>
{
    private readonly Entry[] _entries;
    private readonly List<uint> _addresses = new();
    private uint _generation = 1;

    /// <summary>Creates an empty map.</summary>
    /// <param name="size">One past the highest address the map holds.</param>
    public LoopAddressMap(uint size)
    {
        _entries = new Entry[size];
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
            Array.Clear(_entries);
            _generation = 1;
        }
    }

    public bool ContainsKey(uint address)
    {
        return _entries[address].Generation == _generation;
    }

    public bool TryGetValue(uint address, [MaybeNullWhen(false)] out T value)
    {
        ref Entry entry = ref _entries[address];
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
        ref Entry entry = ref _entries[address];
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
        ref Entry entry = ref _entries[address];
        if (entry.Generation != _generation)
        {
            _addresses.Add(address);
        }
        entry = new Entry(_generation, value);
    }
}
