// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Compilation;

/// <summary>
/// Writes one generated function for a backend, as a stack machine with
/// WebAssembly's structured control flow. The function takes the address of
/// the context block as local 0 and returns the 32-bit value left on the stack.
/// </summary>
/// <remarks>
/// Branches leave nothing on the stack but what was there when the targeted
/// block, loop or if began. Memory accesses take an address
/// (<see cref="CodeType.Address"/>) plus a constant offset; 16-bit accesses
/// are little-endian.
/// </remarks>
public abstract class CodeEmitter
{
    /// <summary>The local holding the context block's address.</summary>
    public const int Context = 0;

    /// <summary>Declares a local and returns its index.</summary>
    public abstract int AddLocal(CodeType type);

    /// <summary>Appends an operation without immediates.</summary>
    public abstract CodeEmitter Op(StackOp op);

    /// <summary>Pushes a 32-bit constant.</summary>
    public abstract CodeEmitter I32Const(int value);

    /// <summary>Pushes a 64-bit constant.</summary>
    public abstract CodeEmitter I64Const(long value);

    /// <summary>Pushes a local.</summary>
    public abstract CodeEmitter LocalGet(int local);

    /// <summary>Pops into a local.</summary>
    public abstract CodeEmitter LocalSet(int local);

    /// <summary>Stores the top of the stack in a local, keeping it.</summary>
    public abstract CodeEmitter LocalTee(int local);

    /// <summary>Loads 32 bits from the address plus <paramref name="offset"/>.</summary>
    public abstract CodeEmitter I32Load(uint offset = 0);

    /// <summary>Loads 64 bits from the address plus <paramref name="offset"/>.</summary>
    public abstract CodeEmitter I64Load(uint offset = 0);

    /// <summary>Loads 16 bits, zero-extended, from the address plus <paramref name="offset"/>.</summary>
    public abstract CodeEmitter I32Load16U(uint offset = 0);

    /// <summary>Loads an address stored in an address slot.</summary>
    public abstract CodeEmitter AddressLoad(uint offset = 0);

    /// <summary>Stores a 32-bit value at the address below it plus <paramref name="offset"/>.</summary>
    public abstract CodeEmitter I32Store(uint offset = 0);

    /// <summary>Stores a 64-bit value at the address below it plus <paramref name="offset"/>.</summary>
    public abstract CodeEmitter I64Store(uint offset = 0);

    /// <summary>Stores the low 16 bits of a 32-bit value at the address below it plus <paramref name="offset"/>.</summary>
    public abstract CodeEmitter I32Store16(uint offset = 0);

    /// <summary>Of the two values below a 32-bit condition, the first when it is nonzero, else the second.</summary>
    public abstract CodeEmitter Select(CodeType type);

    /// <summary>Starts a block; a branch to it continues after its end.</summary>
    public abstract CodeEmitter Block();

    /// <summary>Starts a loop; a branch to it continues at its start.</summary>
    public abstract CodeEmitter Loop();

    /// <summary>Starts an if, taking the condition from the stack.</summary>
    public abstract CodeEmitter If();

    /// <summary>Branches to the enclosing block, loop or if <paramref name="depth"/> levels out (0 the innermost).</summary>
    public abstract CodeEmitter Br(int depth);

    /// <summary>As <see cref="Br"/> when the 32-bit condition on the stack is nonzero.</summary>
    public abstract CodeEmitter BrIf(int depth);

    /// <summary>Branches to depth <paramref name="targets"/>[i] for i on the stack, or to <paramref name="defaultTarget"/>.</summary>
    public abstract CodeEmitter BrTable(int[] targets, int defaultTarget);
}
