// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection.Emit;

namespace GeneralPlus.Compilation.IL;

/// <summary>
/// Writes a generated function as IL: the stack machine maps onto the IL
/// evaluation stack, locals onto IL locals (local 0 is the context argument)
/// and structured blocks onto labels. Addresses are native integers.
/// </summary>
internal sealed partial class ILCode : CodeEmitter
{
    private readonly ILGenerator _il;
    private readonly List<LocalBuilder?> _locals = [null];
    private readonly List<Frame> _frames = [];
    // Temporaries for stores with an offset and for select.
    private readonly LocalBuilder _i32;
    private readonly LocalBuilder _i64;
    private readonly LocalBuilder _condition;
    private readonly LocalBuilder _selectI32;
    private readonly LocalBuilder _selectI64;

    public ILCode(ILGenerator il)
    {
        _il = il;
        _i32 = il.DeclareLocal(typeof(int));
        _i64 = il.DeclareLocal(typeof(long));
        _condition = il.DeclareLocal(typeof(int));
        _selectI32 = il.DeclareLocal(typeof(int));
        _selectI64 = il.DeclareLocal(typeof(long));
    }

    /// <summary>Returns the 32-bit value on the stack; every block, loop and if must have ended.</summary>
    public void Finish()
    {
        if (_frames.Count != 0)
        {
            throw new InvalidOperationException("A block, loop or if is still open.");
        }
        _il.Emit(OpCodes.Ret);
    }

    /// <inheritdoc/>
    public override int AddLocal(CodeType type)
    {
        _locals.Add(_il.DeclareLocal(type switch
        {
            CodeType.I32 => typeof(int),
            CodeType.I64 => typeof(long),
            _ => typeof(nint),
        }));
        return _locals.Count - 1;
    }

    /// <inheritdoc/>
    public override CodeEmitter Op(StackOp op)
    {
        switch (op)
        {
            case StackOp.Else:
            {
                Frame frame = _frames[^1];
                _il.Emit(OpCodes.Br, frame.Target);
                _il.MarkLabel(frame.Else);
                frame.HasElse = true;
                break;
            }
            case StackOp.End:
            {
                Frame frame = _frames[^1];
                _frames.RemoveAt(_frames.Count - 1);
                if (frame.Kind == FrameKind.If && !frame.HasElse)
                {
                    _il.MarkLabel(frame.Else);
                }
                if (frame.Kind != FrameKind.Loop)
                {
                    _il.MarkLabel(frame.Target);
                }
                break;
            }
            case StackOp.I32Eqz:
                _il.Emit(OpCodes.Ldc_I4_0);
                _il.Emit(OpCodes.Ceq);
                break;
            case StackOp.I32Eq:
                _il.Emit(OpCodes.Ceq);
                break;
            case StackOp.I32Ne:
                _il.Emit(OpCodes.Ceq);
                Not();
                break;
            case StackOp.I32LtS:
            case StackOp.I64LtS:
                _il.Emit(OpCodes.Clt);
                break;
            case StackOp.I32LtU:
                _il.Emit(OpCodes.Clt_Un);
                break;
            case StackOp.I32GeU:
                _il.Emit(OpCodes.Clt_Un);
                Not();
                break;
            case StackOp.I64GeS:
                _il.Emit(OpCodes.Clt);
                Not();
                break;
            case StackOp.I32Add:
            case StackOp.I64Add:
                _il.Emit(OpCodes.Add);
                break;
            case StackOp.I32Sub:
            case StackOp.I64Sub:
                _il.Emit(OpCodes.Sub);
                break;
            case StackOp.I32Mul:
                _il.Emit(OpCodes.Mul);
                break;
            case StackOp.I32And:
                _il.Emit(OpCodes.And);
                break;
            case StackOp.I32Or:
                _il.Emit(OpCodes.Or);
                break;
            case StackOp.I32Xor:
                _il.Emit(OpCodes.Xor);
                break;
            case StackOp.I32Shl:
                Mask31();
                _il.Emit(OpCodes.Shl);
                break;
            case StackOp.I32ShrS:
                Mask31();
                _il.Emit(OpCodes.Shr);
                break;
            case StackOp.I32ShrU:
                Mask31();
                _il.Emit(OpCodes.Shr_Un);
                break;
            case StackOp.I32Extend16S:
                _il.Emit(OpCodes.Conv_I2);
                break;
            case StackOp.I32WrapI64:
                _il.Emit(OpCodes.Conv_I4);
                break;
            case StackOp.I64ExtendI32S:
                _il.Emit(OpCodes.Conv_I8);
                break;
            case StackOp.I64ExtendI32U:
                _il.Emit(OpCodes.Conv_U8);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(op));
        }
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter I32Const(int value)
    {
        _il.Emit(OpCodes.Ldc_I4, value);
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter I64Const(long value)
    {
        _il.Emit(OpCodes.Ldc_I8, value);
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter LocalGet(int local)
    {
        if (local == Context)
        {
            _il.Emit(OpCodes.Ldarg_0);
        }
        else
        {
            _il.Emit(OpCodes.Ldloc, _locals[local]!);
        }
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter LocalSet(int local)
    {
        if (local == Context)
        {
            _il.Emit(OpCodes.Starg_S, (byte)0);
        }
        else
        {
            _il.Emit(OpCodes.Stloc, _locals[local]!);
        }
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter LocalTee(int local)
    {
        _il.Emit(OpCodes.Dup);
        return LocalSet(local);
    }

    /// <inheritdoc/>
    public override CodeEmitter I32Load(uint offset = 0) => Load(OpCodes.Ldind_I4, offset);

    /// <inheritdoc/>
    public override CodeEmitter I64Load(uint offset = 0) => Load(OpCodes.Ldind_I8, offset);

    /// <inheritdoc/>
    public override CodeEmitter I32Load16U(uint offset = 0) => Load(OpCodes.Ldind_U2, offset);

    /// <summary>A native pointer: the whole slot.</summary>
    public override CodeEmitter AddressLoad(uint offset = 0) => Load(OpCodes.Ldind_I, offset);

    /// <inheritdoc/>
    public override CodeEmitter I32Store(uint offset = 0) => Store(OpCodes.Stind_I4, _i32, offset);

    /// <inheritdoc/>
    public override CodeEmitter I64Store(uint offset = 0) => Store(OpCodes.Stind_I8, _i64, offset);

    /// <inheritdoc/>
    public override CodeEmitter I32Store16(uint offset = 0) => Store(OpCodes.Stind_I2, _i32, offset);

    /// <inheritdoc/>
    public override CodeEmitter Select(CodeType type)
    {
        // first, second, condition: keep the first when the condition is nonzero.
        LocalBuilder second = type == CodeType.I64 ? _selectI64 : _selectI32;
        Label done = _il.DefineLabel();
        _il.Emit(OpCodes.Stloc, _condition);
        _il.Emit(OpCodes.Stloc, second);
        _il.Emit(OpCodes.Ldloc, _condition);
        _il.Emit(OpCodes.Brtrue, done);
        _il.Emit(OpCodes.Pop);
        _il.Emit(OpCodes.Ldloc, second);
        _il.MarkLabel(done);
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter Block()
    {
        _frames.Add(new Frame(FrameKind.Block, _il.DefineLabel(), default));
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter Loop()
    {
        Label start = _il.DefineLabel();
        _il.MarkLabel(start);
        _frames.Add(new Frame(FrameKind.Loop, start, default));
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter If()
    {
        var frame = new Frame(FrameKind.If, _il.DefineLabel(), _il.DefineLabel());
        _il.Emit(OpCodes.Brfalse, frame.Else);
        _frames.Add(frame);
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter Br(int depth)
    {
        _il.Emit(OpCodes.Br, Target(depth));
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter BrIf(int depth)
    {
        _il.Emit(OpCodes.Brtrue, Target(depth));
        return this;
    }

    /// <inheritdoc/>
    public override CodeEmitter BrTable(int[] targets, int defaultTarget)
    {
        _il.Emit(OpCodes.Switch, targets.Select(Target).ToArray());
        _il.Emit(OpCodes.Br, Target(defaultTarget));
        return this;
    }

    private Label Target(int depth)
    {
        return _frames[_frames.Count - 1 - depth].Target;
    }

    private CodeEmitter Load(OpCode load, uint offset)
    {
        Offset(offset);
        _il.Emit(load);
        return this;
    }

    // The value is on top of the address: set it aside to add the offset.
    private CodeEmitter Store(OpCode store, LocalBuilder temporary, uint offset)
    {
        if (offset != 0)
        {
            _il.Emit(OpCodes.Stloc, temporary);
            Offset(offset);
            _il.Emit(OpCodes.Ldloc, temporary);
        }
        _il.Emit(store);
        return this;
    }

    private void Offset(uint offset)
    {
        if (offset != 0)
        {
            _il.Emit(OpCodes.Ldc_I4, (int)offset);
            _il.Emit(OpCodes.Add);
        }
    }

    private void Not()
    {
        _il.Emit(OpCodes.Ldc_I4_0);
        _il.Emit(OpCodes.Ceq);
    }

    // WebAssembly takes shift counts modulo 32; IL leaves larger ones undefined.
    private void Mask31()
    {
        _il.Emit(OpCodes.Ldc_I4, 31);
        _il.Emit(OpCodes.And);
    }
}
