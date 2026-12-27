// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Diagnostics.Code;
using GeneralPlus.Diagnostics.Registers;

namespace GeneralPlus.Debug;

/// <summary>
/// Names for guest addresses, kept in a per-game text file so findings carry
/// over between sessions: one "ADDRESS NAME [note]" per line, hexadecimal
/// addresses, '#' comments. Code addresses show the nearest label before them
/// with an offset; data addresses show an exact label, or the vendor's name of
/// a hardware register.
/// </summary>
internal sealed class DebugLabels
{
    // Code within this many words after a label is shown relative to it.
    private const uint CodeReach = 0x1000;

    private readonly SortedList<uint, (string Name, string Note)> _labels = [];
    private readonly string? _path;
    private readonly RegisterNames _registers;

    private DebugLabels(string? path, RegisterNames registers)
    {
        _path = path;
        _registers = registers;
    }

    public int Count => _labels.Count;

    /// <summary>The labels as an export names them.</summary>
    public IEnumerable<CodeName> Names => _labels.Select(label => new CodeName(label.Key, label.Value.Name, label.Value.Note));

    /// <summary>The hardware registers as an export names them.</summary>
    public IEnumerable<CodeName> RegisterNames => _registers.All.Select(register => new CodeName(register.Key, register.Value));

    /// <summary>Reads the label file; a missing file starts empty and is created by the first label.</summary>
    public static DebugLabels Load(string? path, RegisterNames registers)
    {
        var labels = new DebugLabels(path is null ? null : Path.GetFullPath(path), registers);
        if (path is null || !File.Exists(path))
        {
            return labels;
        }
        int number = 0;
        foreach (string line in File.ReadLines(path))
        {
            number++;
            string text = line.Trim();
            if (text.Length == 0 || text.StartsWith('#'))
            {
                continue;
            }
            string[] fields = text.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || !TryParseAddress(fields[0], out uint address))
            {
                throw new FormatException($"{path}:{number}: expected ADDRESS NAME [note].");
            }
            labels._labels[address] = (fields[1], fields.Length > 2 ? fields[2] : "");
        }
        return labels;
    }

    public void Set(uint address, string name, string note)
    {
        if (address > MemoryBus.AddressMask || name.Length == 0 || name.Any(char.IsWhiteSpace) || name.Contains('+'))
        {
            throw new ArgumentException("Labels need a 22-bit address and a name without spaces or '+'.");
        }
        _labels[address] = (name, note);
        Save();
    }

    public bool Remove(uint address)
    {
        bool removed = _labels.Remove(address);
        if (removed)
        {
            Save();
        }
        return removed;
    }

    /// <summary>The address a label or register names, so commands accept names in place of addresses.</summary>
    public bool TryFind(string name, out uint address)
    {
        foreach (var label in _labels)
        {
            if (label.Value.Name == name)
            {
                address = label.Key;
                return true;
            }
        }
        return _registers.TryFind(name, out address);
    }

    /// <summary>The exact label at an address, if any.</summary>
    public string? At(uint address)
    {
        return _labels.TryGetValue(address, out var label) ? label.Name : null;
    }

    /// <summary>A code address with the nearest label at or before it: "019d71 move+0x14".</summary>
    public string Code(uint address)
    {
        return CodeName(address) is string name ? $"{Hex(address)} {name}" : Hex(address);
    }

    /// <summary>The nearest label at or before a code address, with any offset: "move+0x14"; null without one in reach.</summary>
    public string? CodeName(uint address)
    {
        int index = NearestAtOrBefore(address);
        if (index < 0)
        {
            return null;
        }
        uint start = _labels.Keys[index];
        if (address - start >= CodeReach)
        {
            return null;
        }
        string name = _labels.Values[index].Name;
        return address == start ? name : string.Create(CultureInfo.InvariantCulture, $"{name}+0x{address - start:x}");
    }

    /// <summary>The exact label at a data address, or the name of the register there.</summary>
    public string? DataName(uint address)
    {
        return At(address) ?? _registers.At(address);
    }

    /// <summary>A data address with its name: "001901 player_x".</summary>
    public string Data(uint address)
    {
        return DataName(address) is string name ? $"{Hex(address)} {name}" : Hex(address);
    }

    public string List()
    {
        if (_labels.Count == 0)
        {
            return "labels none" + (_path is null ? " (no --labels file)" : "");
        }
        return string.Join('\n', _labels.Select(label =>
            $"{Hex(label.Key)} {label.Value.Name}{(label.Value.Note.Length == 0 ? "" : $"  # {label.Value.Note}")}".TrimEnd()));
    }

    public static bool TryParseAddress(string text, out uint address)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        return uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
    }

    public static string Hex(uint address)
    {
        return address.ToString("x6", CultureInfo.InvariantCulture);
    }

    private int NearestAtOrBefore(uint address)
    {
        IList<uint> keys = _labels.Keys;
        int low = 0;
        int high = keys.Count - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (keys[middle] <= address)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        return found;
    }

    /// <summary>Rewrites the file sorted by address; without a file, labels last for the session.</summary>
    private void Save()
    {
        if (_path is null)
        {
            return;
        }
        File.WriteAllLines(_path, _labels.Select(label =>
            $"{Hex(label.Key)} {label.Value.Name} {label.Value.Note}".TrimEnd()));
    }
}
