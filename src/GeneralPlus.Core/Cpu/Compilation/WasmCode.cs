// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// The body of one WebAssembly function: its extra locals and instructions.
/// Parameters are locals 0 to n-1; <see cref="AddLocal"/> numbers the rest.
/// </summary>
internal sealed class WasmCode
{
    private readonly List<byte> _instructions = [];
    private readonly List<WasmValueType> _locals = [];
    private readonly int _parameters;

    public WasmCode(int parameters)
    {
        _parameters = parameters;
    }

    /// <summary>Declares a local and returns its index.</summary>
    public int AddLocal(WasmValueType type)
    {
        _locals.Add(type);
        return _parameters + _locals.Count - 1;
    }

    public WasmCode Op(WasmOp op)
    {
        _instructions.Add((byte)op);
        return this;
    }

    public WasmCode I32Const(int value)
    {
        _instructions.Add(0x41);
        WasmEncoding.WriteSigned(_instructions, value);
        return this;
    }

    public WasmCode I64Const(long value)
    {
        _instructions.Add(0x42);
        WasmEncoding.WriteSigned(_instructions, value);
        return this;
    }

    public WasmCode LocalGet(int local) => Indexed(0x20, local);

    public WasmCode LocalSet(int local) => Indexed(0x21, local);

    public WasmCode LocalTee(int local) => Indexed(0x22, local);

    public WasmCode I32Load(uint offset = 0) => Memory(0x28, 2, offset);

    public WasmCode I64Load(uint offset = 0) => Memory(0x29, 3, offset);

    public WasmCode I32Load8U(uint offset = 0) => Memory(0x2d, 0, offset);

    public WasmCode I32Load16U(uint offset = 0) => Memory(0x2f, 1, offset);

    public WasmCode I32Store(uint offset = 0) => Memory(0x36, 2, offset);

    public WasmCode I64Store(uint offset = 0) => Memory(0x37, 3, offset);

    public WasmCode I32Store16(uint offset = 0) => Memory(0x3b, 1, offset);

    /// <summary>Starts a block without a result; <c>br</c> to it continues after its end.</summary>
    public WasmCode Block() => Structured(0x02);

    /// <summary>Starts a loop without a result; <c>br</c> to it continues at its start.</summary>
    public WasmCode Loop() => Structured(0x03);

    /// <summary>Starts an if without a result, taking the condition from the stack.</summary>
    public WasmCode If() => Structured(0x04);

    public WasmCode Br(int depth) => Indexed(0x0c, depth);

    /// <summary>Branches to <paramref name="targets"/>[i] for i on the stack, or to <paramref name="defaultTarget"/>.</summary>
    public WasmCode BrTable(int[] targets, int defaultTarget)
    {
        _instructions.Add(0x0e);
        WasmEncoding.WriteUnsigned(_instructions, (ulong)targets.Length);
        foreach (int target in targets)
        {
            WasmEncoding.WriteUnsigned(_instructions, (ulong)target);
        }
        WasmEncoding.WriteUnsigned(_instructions, (ulong)defaultTarget);
        return this;
    }

    public WasmCode BrIf(int depth) => Indexed(0x0d, depth);

    /// <summary>Appends the function's encoding: size, locals and instructions, terminated by <c>end</c>.</summary>
    internal void WriteBody(List<byte> output)
    {
        var body = new List<byte>();
        // Locals are declared in runs of the same type.
        var runs = new List<(int Count, WasmValueType Type)>();
        foreach (WasmValueType type in _locals)
        {
            if (runs.Count > 0 && runs[^1].Type == type)
            {
                runs[^1] = (runs[^1].Count + 1, type);
            }
            else
            {
                runs.Add((1, type));
            }
        }
        WasmEncoding.WriteUnsigned(body, (ulong)runs.Count);
        foreach ((int count, WasmValueType type) in runs)
        {
            WasmEncoding.WriteUnsigned(body, (ulong)count);
            body.Add((byte)type);
        }
        body.AddRange(_instructions);
        body.Add((byte)WasmOp.End);
        WasmEncoding.WriteUnsigned(output, (ulong)body.Count);
        output.AddRange(body);
    }

    private WasmCode Indexed(byte opcode, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        _instructions.Add(opcode);
        WasmEncoding.WriteUnsigned(_instructions, (ulong)index);
        return this;
    }

    private WasmCode Memory(byte opcode, uint alignment, uint offset)
    {
        _instructions.Add(opcode);
        WasmEncoding.WriteUnsigned(_instructions, alignment);
        WasmEncoding.WriteUnsigned(_instructions, offset);
        return this;
    }

    private WasmCode Structured(byte opcode)
    {
        _instructions.Add(opcode);
        _instructions.Add(0x40);
        return this;
    }
}
