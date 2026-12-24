// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Compilation.IL;

/// <summary>
/// Compiles blocks to IL with the shared <see cref="BlockTranslator"/>, which
/// the JIT turns into native code (docs/RECOMPILER.md). Only where code
/// is JIT-compiled: desktop and Android CoreCLR, not Native AOT or WebAssembly.
/// </summary>
/// <remarks>
/// <para>
/// Each block is a static method of its own type in a collectible dynamic
/// assembly. The apps compile beside the emulation (<see cref="Begin"/>), fully
/// optimized at once: a scene can bring in hundreds of blocks a second, each
/// milliseconds of work on a phone. Compiled on the emulation thread, as the
/// checks do, methods take part in tiered compilation instead: the first call
/// compiles quickly, and the JIT later optimizes the blocks that keep running.
/// Blocks are grouped into assemblies of <see cref="BlocksPerAssembly"/>, so code that is
/// released can be unloaded once its whole group is.
/// </para>
/// <para>
/// A block's method takes the context block's address and returns an exit
/// code, or another block's handle negated to chain: <see cref="Run"/> then
/// calls that block on the same context. Handles are therefore positive.
/// </para>
/// </remarks>
public sealed unsafe partial class ILBlockCompiler : BlockCompiler
{
    private const int BlocksPerAssembly = 256;

    // Entry points by handle, and the methods that keep their assemblies alive.
    private delegate* managed<nint, int>[] _functions = new delegate* managed<nint, int>[256];
    private MethodInfo?[] _methods = new MethodInfo?[256];
    private readonly Stack<int> _free = new();
    private int _next = 1;
    private ModuleBuilder? _module;
    private int _blocksInModule;
    private int _types;

    /// <summary>
    /// Runs before a block is compiled by default. A compiled block costs a
    /// JIT compilation, far more than WebAssembly takes: measured on the
    /// desktop, compiling after fewer runs made games slower overall.
    /// </summary>
    public const int DefaultCompileThreshold = 1024;

    private readonly int _compileThreshold;

    private readonly bool _background;

    private ILBlockCompiler(int compileThreshold, bool background)
    {
        _background = background;
        _compileThreshold = compileThreshold;
    }

    /// <inheritdoc/>
    public override int CompileThreshold => _compileThreshold;

    /// <summary>A compiler, or null where emitted IL would not be JIT-compiled.</summary>
    /// <param name="compileThreshold">Runs before a block is compiled; tests compile sooner to cover more code.</param>
    /// <param name="background">Whether blocks compile on another thread, so that when they start to run compiled depends on the host's speed.</param>
    [RequiresDynamicCode("Blocks are compiled to IL at run time.")]
    public static ILBlockCompiler? Create(int compileThreshold = DefaultCompileThreshold, bool background = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(compileThreshold, 1);
        return RuntimeFeature.IsDynamicCodeCompiled ? new ILBlockCompiler(compileThreshold, background) : null;
    }

    /// <inheritdoc/>
    public override bool CanCompile(ReadOnlySpan<BlockInstruction> instructions)
    {
        return BlockTranslator.CanTranslate(instructions);
    }

    /// <inheritdoc/>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Instances exist only through Create, which requires dynamic code.")]
    public override int Compile(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout,
        out uint[] cachedRegisters)
    {
        return Install(Emit(instructions, addresses, bus, layout, out cachedRegisters));
    }

    [RequiresDynamicCode("Blocks are compiled to IL at run time.")]
    private MethodInfo Emit(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout,
        out uint[] cachedRegisters)
    {
        if (_module is null || _blocksInModule == BlocksPerAssembly)
        {
            AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName("GeneralPlus.Blocks"), AssemblyBuilderAccess.RunAndCollect);
            _module = assembly.DefineDynamicModule("Blocks");
            _blocksInModule = 0;
        }
        TypeBuilder type = _module.DefineType("Block" + _types++, TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        MethodBuilder builder = type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static, typeof(int), [typeof(nint)]);
        if (_background)
        {
            builder.SetImplementationFlags(MethodImplAttributes.IL | MethodImplAttributes.AggressiveOptimization);
        }
        var code = new ILCode(builder.GetILGenerator());
        cachedRegisters = BlockTranslator.Translate(instructions, addresses, bus, layout, code);
        code.Finish();
        MethodInfo method = type.CreateType().GetMethod("Run")!;
        _blocksInModule++;
        return method;
    }

    private int Install(MethodInfo method)
    {
        int handle = _free.Count > 0 ? _free.Pop() : _next++;
        if (handle >= _methods.Length)
        {
            Array.Resize(ref _methods, _methods.Length * 2);
            var functions = new delegate* managed<nint, int>[_methods.Length];
            for (int index = 0; index < _functions.Length; index++)
            {
                functions[index] = _functions[index];
            }
            _functions = functions;
        }
        _methods[handle] = method;
        _functions[handle] = (delegate* managed<nint, int>)method.MethodHandle.GetFunctionPointer();
        return handle;
    }

    /// <inheritdoc/>
    public override void Release(int function)
    {
        _methods[function] = null;
        _functions[function] = null;
        _free.Push(function);
    }

    /// <inheritdoc/>
    public override int Run(int function, nint context)
    {
        int exit = _functions[function](context);
        while (exit < 0)
        {
            exit = _functions[-exit](context);
        }
        return exit;
    }
}
