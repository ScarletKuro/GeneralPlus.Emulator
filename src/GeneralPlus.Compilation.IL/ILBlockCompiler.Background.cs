// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Compilation.IL;

// Compiling beside the emulation: one block at a time, in the order they were asked for, skipping abandoned ones.
public sealed unsafe partial class ILBlockCompiler
{
    private readonly Queue<Compilation> _waiting = new();
    private bool _working;

    /// <inheritdoc/>
    public override BlockCompilation? Begin(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout)
    {
        if (!_background)
        {
            return null;
        }
        var compilation = new Compilation(this, instructions, addresses, bus, layout);
        lock (_waiting)
        {
            _waiting.Enqueue(compilation);
            if (!_working)
            {
                _working = true;
                ThreadPool.UnsafeQueueUserWorkItem(static compiler => compiler.CompileWaiting(), this, preferLocal: false);
            }
        }
        return compilation;
    }

    private void CompileWaiting()
    {
        while (true)
        {
            Compilation? compilation;
            lock (_waiting)
            {
                if (!_waiting.TryDequeue(out compilation))
                {
                    _working = false;
                    return;
                }
            }
            compilation.Run();
        }
    }

    private sealed class Compilation(ILBlockCompiler compiler, BlockInstruction[] instructions, uint[] addresses, CpuBus bus,
        UnspMemoryLayout layout) : BlockCompilation
    {
        private MethodInfo? _method;
        private uint[] _cachedRegisters = [];
        private Exception? _failure;
        private volatile bool _completed;
        private volatile bool _abandoned;

        public override bool IsCompleted => _completed;

        public override void Abandon()
        {
            _abandoned = true;
        }

        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Instances exist only through Create, which requires dynamic code.")]
        public void Run()
        {
            if (_abandoned)
            {
                return;
            }
            try
            {
                _method = compiler.Emit(instructions, addresses, bus, layout, out _cachedRegisters);
                // Otherwise the JIT would run at the first call, on the emulation thread.
                RuntimeHelpers.PrepareMethod(_method.MethodHandle);
            }
            catch (Exception exception)
            {
                // Reported where the block is installed; nothing may escape on a pool thread.
                _failure = exception;
            }
            _completed = true;
        }

        public override int Install(out uint[] cachedRegisters)
        {
            if (_method is null || _failure is not null)
            {
                throw new InvalidOperationException("The block could not be compiled.", _failure);
            }
            cachedRegisters = _cachedRegisters;
            return compiler.Install(_method);
        }
    }
}
