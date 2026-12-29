// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics.Registers;

/// <summary>The vendor's names for a chip family's hardware registers, read from the lists beside this file.</summary>
public sealed class RegisterNames
{
    private readonly Dictionary<uint, string> _names = [];
    private readonly Dictionary<string, uint> _addresses = new(StringComparer.OrdinalIgnoreCase);

    private RegisterNames(string list)
    {
        using Stream stream = typeof(RegisterNames).Assembly.GetManifestResourceStream(list)
            ?? throw new InvalidOperationException($"The register list {list} is missing.");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0 && !line.StartsWith('#'))
            {
                Add(line.Split(' '));
            }
        }
    }

    /// <summary>The names for a machine's chip family.</summary>
    public static RegisterNames For(IMachine machine)
    {
        return new RegisterNames(machine is Gpl162xx ? "gpl162xx.txt" : "gpl951xx.txt");
    }

    /// <summary>The name of the register at an address, such as "P_IOA_Data" or "P_SPU_ChPan[3]"; null when none is known.</summary>
    public string? At(uint address)
    {
        return _names.GetValueOrDefault(address);
    }

    /// <summary>Every named register, by address.</summary>
    public IEnumerable<KeyValuePair<uint, string>> All => _names.OrderBy(name => name.Key);

    /// <summary>The address of a register by its name, in any case.</summary>
    public bool TryFind(string name, out uint address)
    {
        return _addresses.TryGetValue(name, out address);
    }

    private void Add(string[] fields)
    {
        uint address = uint.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (fields.Length == 2)
        {
            Add(address, fields[1]);
            return;
        }
        uint count = uint.Parse(fields[2], CultureInfo.InvariantCulture);
        uint stride = uint.Parse(fields[3], CultureInfo.InvariantCulture);
        for (uint index = 0; index < count; index++)
        {
            Add(address + (index * stride), string.Create(CultureInfo.InvariantCulture, $"{fields[1]}[{index}]"));
        }
    }

    private void Add(uint address, string name)
    {
        _names.Add(address, name);
        _addresses.TryAdd(name, address);
    }
}
