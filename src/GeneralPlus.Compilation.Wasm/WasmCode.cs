// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Compilation.Wasm;

/// <summary>
/// The body of one WebAssembly function: its extra locals and instructions.
/// Parameters are locals 0 to n-1; <see cref="AddLocal"/> numbers the rest.
/// Addresses are 32-bit, as WebAssembly's linear memory takes them.
/// </summary>
internal sealed class WasmCode : CodeEmitter
{
    private readonly List<byte> _instructions = [];
    private readonly List<WasmValueType> _locals = [];
    private readonly int _parameters;

    public WasmCode(int parameters)
    {
        _parameters = parameters;
    }

    /// <inheritdoc/>
    public override int AddLocal(CodeType type)
    {
        _locals.Add(type == CodeType.I64 ? WasmValueType.I64 : WasmValueType.I32);
        return _parameters + _locals.Count - 1;
    }

    /// <inheritdoc/>
    public override CodeEmitter Op(StackOp op)
    {
        return Op(op switch
        {
            StackOp.Else => WasmOp.Else,
            StackOp.End => WasmOp.End,
            StackOp.I32Eqz => WasmOp.I32Eqz,
            StackOp.I32Eq => WasmOp.I32Eq,
            StackOp.I32Ne => WasmOp.I32Ne,
            StackOp.I32LtS => WasmOp.I32LtS,
            StackOp.I32LtU => WasmOp.I32LtU,
            StackOp.I32GeU => WasmOp.I32GeU,
            StackOp.I32Add => WasmOp.I32Add,
            StackOp.I32Sub => WasmOp.I32Sub,
            StackOp.I32Mul => WasmOp.I32Mul,
            StackOp.I32And => WasmOp.I32And,
            StackOp.I32Or => WasmOp.I32Or,
            StackOp.I32Xor => WasmOp.I32Xor,
            StackOp.I32Shl => WasmOp.I32Shl,
            StackOp.I32ShrS => WasmOp.I32ShrS,
            StackOp.I32ShrU => WasmOp.I32ShrU,
            StackOp.I32Extend16S => WasmOp.I32Extend16S,
            StackOp.I64LtS => WasmOp.I64LtS,
            StackOp.I64GeS => WasmOp.I64GeS,
            StackOp.I64Add => WasmOp.I64Add,
            StackOp.I64Sub => WasmOp.I64Sub,
            StackOp.I32WrapI64 => WasmOp.I32WrapI64,
            StackOp.I64ExtendI32S => WasmOp.I64ExtendI32S,
            StackOp.I64ExtendI32U => WasmOp.I64ExtendI32U,
            _ => throw new ArgumentOutOfRangeException(nameof(op)),
        });
    }

    /// <summary>Appends an instruction without immediates by its encoding.</summary>
    public WasmCode Op(WasmOp op)
    {
        _instructions.Add((byte)op);
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter I32Const(int value)
    {
        _instructions.Add(0x41);
        WasmEncoding.WriteSigned(_instructions, value);
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter I64Const(long value)
    {
        _instructions.Add(0x42);
        WasmEncoding.WriteSigned(_instructions, value);
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter LocalGet(int local) => Indexed(0x20, local);

    /// <inheritdoc/>
    public override CodeEmitter LocalSet(int local) => Indexed(0x21, local);

    /// <inheritdoc/>
    public override CodeEmitter LocalTee(int local) => Indexed(0x22, local);

    /// <inheritdoc/>
    public override CodeEmitter I32Load(uint offset = 0) => Memory(0x28, 2, offset);

    /// <inheritdoc/>
    public override CodeEmitter I64Load(uint offset = 0) => Memory(0x29, 3, offset);

    /// <inheritdoc/>
    public override CodeEmitter I32Load16U(uint offset = 0) => Memory(0x2f, 1, offset);

    /// <summary>A 32-bit address: the low half of the slot.</summary>
    public override CodeEmitter AddressLoad(uint offset = 0) => I32Load(offset);

    /// <inheritdoc/>
    public override CodeEmitter I32Store(uint offset = 0) => Memory(0x36, 2, offset);

    /// <inheritdoc/>
    public override CodeEmitter I64Store(uint offset = 0) => Memory(0x37, 3, offset);

    /// <inheritdoc/>
    public override CodeEmitter I32Store16(uint offset = 0) => Memory(0x3b, 1, offset);

    /// <inheritdoc/>
    public override CodeEmitter Select(CodeType type) => Op(WasmOp.Select);

    /// <inheritdoc/>
    public override CodeEmitter Block() => Structured(0x02);

    /// <inheritdoc/>
    public override CodeEmitter Loop() => Structured(0x03);

    /// <inheritdoc/>
    public override CodeEmitter If() => Structured(0x04);

    /// <inheritdoc/>
    public override CodeEmitter Br(int depth) => Indexed(0x0c, depth);

    /// <inheritdoc/>
    public override CodeEmitter BrTable(int[] targets, int defaultTarget)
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

    /// <inheritdoc/>
    public override CodeEmitter BrIf(int depth) => Indexed(0x0d, depth);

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
