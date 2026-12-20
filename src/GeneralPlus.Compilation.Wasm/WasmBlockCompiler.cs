// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Compilation.Wasm;

/// <summary>
/// Compiles blocks to WebAssembly modules with the shared <see cref="BlockTranslator"/>
/// (docs/RECOMPILER.md); a platform supplies how modules are installed and run.
/// </summary>
/// <remarks>
/// Generated modules import the host's memory as <c>env.memory</c> and export
/// one function, <see cref="ExportName"/>, taking the address of a context
/// block and returning an exit code, or a function handle negated to chain:
/// <see cref="BlockCompiler.Run"/> then calls that function on the same
/// context, until one returns an exit code. Handles are therefore positive.
/// Implementations override <see cref="BlockCompiler.Run"/> directly, so the
/// hot path stays one virtual call.
/// </remarks>
public abstract class WasmBlockCompiler : BlockCompiler
{
    /// <summary>The name under which a generated module exports its function.</summary>
    public const string ExportName = "run";

    /// <summary>Installs a module and returns a handle for <see cref="BlockCompiler.Run"/>.</summary>
    protected abstract int Install(byte[] module);

    /// <inheritdoc/>
    public sealed override bool CanCompile(ReadOnlySpan<BlockInstruction> instructions)
    {
        return BlockTranslator.CanTranslate(instructions);
    }

    /// <inheritdoc/>
    public sealed override int Compile(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout,
        out uint[] cachedRegisters)
    {
        var module = new WasmModuleBuilder();
        int type = module.AddType([WasmValueType.I32], [WasmValueType.I32]);
        cachedRegisters = BlockTranslator.Translate(instructions, addresses, bus, layout, module.AddFunction(type, ExportName));
        return Install(module.ToArray());
    }

    /// <summary>
    /// Whether installing and running generated code works: a function that
    /// chains to one reading and writing the context block must give the
    /// expected value and leave the expected memory. Compilers that fail are
    /// not used.
    /// </summary>
    public bool SelfTest()
    {
        int[] context = [0x1234, 0];
        GCHandle pin = GCHandle.Alloc(context, GCHandleType.Pinned);
        try
        {
            // context[1] = context[0] + 1; return context[0] ^ 0x5a5a
            int target = Install(SelfTestModule(code => code
                .LocalGet(0).LocalGet(0).I32Load().I32Const(1).Op(StackOp.I32Add).I32Store(4)
                .LocalGet(0).I32Load().I32Const(0x5a5a).Op(StackOp.I32Xor)));
            // Chains to the first.
            int chain = Install(SelfTestModule(code => code.I32Const(-target)));
            int result = Run(chain, pin.AddrOfPinnedObject());
            Release(chain);
            Release(target);
            return target > 0 && chain > 0 && result == (0x1234 ^ 0x5a5a) && context[1] == 0x1235;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
        finally
        {
            pin.Free();
        }
    }

    private static byte[] SelfTestModule(Action<CodeEmitter> body)
    {
        var module = new WasmModuleBuilder();
        int type = module.AddType([WasmValueType.I32], [WasmValueType.I32]);
        body(module.AddFunction(type, ExportName));
        return module.ToArray();
    }
}
