// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// Builds a WebAssembly module whose functions use the host's memory, imported
/// as <c>env.memory</c>, and are exported by name. Generated code addresses
/// guest state in that memory, so modules need no other imports.
/// </summary>
internal sealed class WasmModuleBuilder
{
    private readonly List<(WasmValueType[] Parameters, WasmValueType[] Results)> _types = [];
    private readonly List<(int Type, string Export, WasmCode Code)> _functions = [];

    /// <summary>Adds a function signature, reusing an identical one, and returns its index.</summary>
    public int AddType(WasmValueType[] parameters, WasmValueType[] results)
    {
        for (int index = 0; index < _types.Count; index++)
        {
            if (_types[index].Parameters.AsSpan().SequenceEqual(parameters) && _types[index].Results.AsSpan().SequenceEqual(results))
            {
                return index;
            }
        }
        _types.Add((parameters, results));
        return _types.Count - 1;
    }

    /// <summary>Adds an exported function of signature <paramref name="type"/> and returns its body to fill in.</summary>
    public WasmCode AddFunction(int type, string export)
    {
        var code = new WasmCode(_types[type].Parameters.Length);
        _functions.Add((type, export, code));
        return code;
    }

    public byte[] ToArray()
    {
        var output = new List<byte> { 0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00 };

        Section(output, 1, section =>
        {
            WasmEncoding.WriteUnsigned(section, (ulong)_types.Count);
            foreach ((WasmValueType[] parameters, WasmValueType[] results) in _types)
            {
                section.Add(0x60);
                WasmEncoding.WriteUnsigned(section, (ulong)parameters.Length);
                section.AddRange(parameters.Select(type => (byte)type));
                WasmEncoding.WriteUnsigned(section, (ulong)results.Length);
                section.AddRange(results.Select(type => (byte)type));
            }
        });

        Section(output, 2, section =>
        {
            WasmEncoding.WriteUnsigned(section, 1);
            WasmEncoding.WriteName(section, "env");
            WasmEncoding.WriteName(section, "memory");
            // A memory of at least one page, without a maximum.
            section.Add(0x02);
            section.Add(0x00);
            WasmEncoding.WriteUnsigned(section, 1);
        });

        Section(output, 3, section =>
        {
            WasmEncoding.WriteUnsigned(section, (ulong)_functions.Count);
            foreach ((int type, _, _) in _functions)
            {
                WasmEncoding.WriteUnsigned(section, (ulong)type);
            }
        });

        Section(output, 7, section =>
        {
            WasmEncoding.WriteUnsigned(section, (ulong)_functions.Count);
            for (int index = 0; index < _functions.Count; index++)
            {
                WasmEncoding.WriteName(section, _functions[index].Export);
                section.Add(0x00);
                WasmEncoding.WriteUnsigned(section, (ulong)index);
            }
        });

        Section(output, 10, section =>
        {
            WasmEncoding.WriteUnsigned(section, (ulong)_functions.Count);
            foreach ((_, _, WasmCode code) in _functions)
            {
                code.WriteBody(section);
            }
        });

        return [.. output];
    }

    private static void Section(List<byte> output, byte id, Action<List<byte>> write)
    {
        var section = new List<byte>();
        write(section);
        output.Add(id);
        WasmEncoding.WriteUnsigned(output, (ulong)section.Count);
        output.AddRange(section);
    }
}
