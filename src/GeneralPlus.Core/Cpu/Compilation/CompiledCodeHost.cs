// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// Installs and runs WebAssembly generated for guest code. Only the browser
/// build has one; without a host the CPU interprets everything.
/// </summary>
/// <remarks>
/// Generated modules import the host's memory as <c>env.memory</c> and export
/// one function, <see cref="ExportName"/>, taking the address of a context
/// block and returning an exit code. An abstract class rather than an
/// interface: <see cref="Run"/> is on the hot path, and under WebAssembly a
/// virtual call is cheaper than an interface call.
/// </remarks>
public abstract class CompiledCodeHost
{
    /// <summary>The name under which a generated module exports its function.</summary>
    public const string ExportName = "run";

    /// <summary>Installs a module and returns a handle for <see cref="Run"/>.</summary>
    public abstract int Install(byte[] module);

    /// <summary>Releases an installed function: its handle may be reused by a later <see cref="Install"/>.</summary>
    public abstract void Release(int function);

    /// <summary>Runs an installed function on the context block at <paramref name="context"/>; returns its exit code.</summary>
    /// <remarks>Generated code neither allocates nor calls managed code, and every call is bounded.</remarks>
    public abstract int Run(int function, nint context);

    private unsafe byte* _scratch;
    private int _scratchSize;

    /// <summary>Frees the scratch memory with the host: nothing uses it once the host is unreachable.</summary>
    unsafe ~CompiledCodeHost()
    {
        NativeMemory.Free(_scratch);
    }

    /// <summary>
    /// Fixed-address scratch memory for the context block and queue of
    /// compiled calls, owned by the host for its lifetime. CPUs sharing a host
    /// share it: each compiled call sets up everything it reads, and calls run
    /// one at a time.
    /// </summary>
    internal unsafe byte* Scratch(int size)
    {
        if (size > _scratchSize)
        {
            NativeMemory.Free(_scratch);
            _scratch = (byte*)NativeMemory.AllocZeroed((nuint)size);
            _scratchSize = size;
        }
        return _scratch;
    }

    /// <summary>
    /// Whether installing and running generated code works: a function that
    /// reads and writes the context block must return the expected value and
    /// leave the expected memory. Hosts that fail are not used.
    /// </summary>
    public bool SelfTest()
    {
        var module = new WasmModuleBuilder();
        int type = module.AddType([WasmValueType.I32], [WasmValueType.I32]);
        // context[1] = context[0] + 1; return context[0] ^ 0x5a5a
        module.AddFunction(type, ExportName)
            .LocalGet(0).LocalGet(0).I32Load().I32Const(1).Op(WasmOp.I32Add).I32Store(4)
            .LocalGet(0).I32Load().I32Const(0x5a5a).Op(WasmOp.I32Xor);
        int[] context = [0x1234, 0];
        GCHandle pin = GCHandle.Alloc(context, GCHandleType.Pinned);
        try
        {
            int function = Install(module.ToArray());
            int result = Run(function, pin.AddrOfPinnedObject());
            Release(function);
            return result == (0x1234 ^ 0x5a5a) && context[1] == 0x1235;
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
}
