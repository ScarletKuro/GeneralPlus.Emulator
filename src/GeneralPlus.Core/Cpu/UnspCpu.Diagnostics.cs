// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    private MemoryObservation? _memoryObservation;

    /// <summary>Observes CPU bus reads (including instruction fetches) and writes until disposed.</summary>
    /// <remarks>Use machine StepInstruction while attached. Direct memory and decoded blocks are disabled.
    /// DMA and other device accesses are outside this CPU-only observer. Observers must not mutate the CPU.</remarks>
    public IDisposable ObserveMemoryAccesses(Action<uint, ushort, bool> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (_memoryObservation is not null || _executing)
        {
            throw new InvalidOperationException("CPU observation is already active or the CPU is running.");
        }
        _memoryObservation = new MemoryObservation(this, observer);
        return _memoryObservation;
    }

    private sealed class MemoryObservation : IDisposable
    {
        private readonly UnspCpu _cpu;
        private readonly CpuBus _bus;
        private readonly Action<uint, ushort, bool> _observer;
        private readonly ushort[]? _ram;
        private readonly byte[]? _flash;
        private readonly bool _directWrites;

        public MemoryObservation(UnspCpu cpu, Action<uint, ushort, bool> observer)
        {
            _cpu = cpu;
            _bus = cpu._bus;
            _observer = observer;
            _ram = cpu._directRam;
            _flash = cpu._directFlash;
            _directWrites = cpu.DirectRamWrites;
            cpu._directRam = null;
            cpu._directFlash = null;
            cpu.DirectRamWrites = false;
            cpu.InvalidateDecodedBlocks();
            cpu._bus = new ObservedBus(_bus, observer);
        }

        /// <summary>Reports an instruction word that did not come from the bus.</summary>
        public void ReportFetch(uint address, ushort word) => _observer(address, word, false);

        public void Dispose()
        {
            if (_cpu._memoryObservation != this)
            {
                return;
            }
            _cpu._bus = _bus;
            _cpu._directRam = _ram;
            _cpu._directFlash = _flash;
            _cpu.DirectRamWrites = _directWrites;
            _cpu.InvalidateDecodedBlocks();
            _cpu._memoryObservation = null;
        }
    }

    /// <summary>Passes accesses to the CPU's bus and reports each to the observer afterwards.</summary>
    private sealed class ObservedBus(CpuBus bus, Action<uint, ushort, bool> observer) : CpuBus
    {
        public override ushort Read(uint address)
        {
            ushort value = bus.Read(address);
            observer(address, value, false);
            return value;
        }

        public override void Write(uint address, ushort value)
        {
            bus.Write(address, value);
            observer(address, value, true);
        }
    }
}
