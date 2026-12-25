// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>
/// Finds hardware the model lacks without knowing it: registers firmware reads
/// that have no handler, so that they return a stored word. Observes the
/// machine from its construction until disposed.
/// </summary>
/// <remarks>
/// A register whose word the model changes by itself, such as a status flag, is
/// recognised by returning something firmware did not write; while such a flag
/// stays clear it is reported too. On a machine resumed from a save, writes
/// made before the save are not known.
/// </remarks>
public sealed class RegisterCoverage : IDisposable
{
    private readonly IMachine _machine;
    private readonly RegisterMap _registers;
    private readonly Action<uint, ushort, bool>? _previous;
    private readonly Usage[] _usage = new Usage[RegisterMap.Last - RegisterMap.First + 1];

    /// <summary>Starts recording the machine's register accesses; an observer already attached keeps receiving them.</summary>
    /// <param name="machine">The machine to observe.</param>
    public RegisterCoverage(IMachine machine)
    {
        _machine = machine;
        _registers = MachineInspector.Registers(machine);
        _previous = MachineInspector.ExchangeObserver(machine, Observe);
    }

    /// <summary>Registers that always read zero because neither firmware nor the model ever wrote them, by address.</summary>
    public UnansweredRead[] Unanswered()
    {
        return Unhandled(written: false)
            .Select(address => (address, usage: _usage[address - RegisterMap.First]))
            .Select(entry => new UnansweredRead(entry.address, entry.usage.Reads, entry.usage.FirstFrame))
            .ToArray();
    }

    /// <summary>Registers that only returned what firmware last wrote, by address: settings, or status the model does not provide.</summary>
    public uint[] ReadBack() => Unhandled(written: true).ToArray();

    /// <inheritdoc/>
    public void Dispose() => MachineInspector.ExchangeObserver(_machine, _previous);

    private IEnumerable<uint> Unhandled(bool written)
    {
        for (uint address = RegisterMap.First; address <= RegisterMap.Last; address++)
        {
            Usage usage = _usage[address - RegisterMap.First];
            if (usage.Reads > 0 && !usage.Provided && usage.Written == written && !_registers.HasHandler(address))
            {
                yield return address;
            }
        }
    }

    private void Observe(uint address, ushort value, bool write)
    {
        _previous?.Invoke(address, value, write);
        ref Usage usage = ref _usage[address - RegisterMap.First];
        if (write)
        {
            usage.Written = true;
            usage.Stored = value;
            return;
        }
        if (usage.Reads++ == 0)
        {
            usage.FirstFrame = _machine.Frames;
        }
        usage.Provided |= value != usage.Stored;
    }

    private struct Usage
    {
        public long Reads;
        public ulong FirstFrame;
        public ushort Stored;
        public bool Written;
        /// <summary>Whether a read returned something firmware did not write.</summary>
        public bool Provided;
    }
}
