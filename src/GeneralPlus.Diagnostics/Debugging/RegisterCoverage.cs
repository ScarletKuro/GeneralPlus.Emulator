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
        return Unhandled(static usage => !usage.Written)
            .Select(address => (address, usage: _usage[address - RegisterMap.First]))
            .Select(entry => new UnansweredRead(entry.address, entry.usage.Reads, entry.usage.FirstFrame))
            .ToArray();
    }

    /// <summary>
    /// Registers that read zero before firmware first wrote them, by address:
    /// settings changed bit by bit, or status the model does not provide.
    /// </summary>
    public uint[] ReadBeforeWritten() => Unhandled(static usage => usage.Written && usage.ReadsBeforeWrite > 0).ToArray();

    /// <summary>Registers that only returned what firmware had written, by address: settings, or status the model does not provide.</summary>
    public uint[] ReadBack() => Unhandled(static usage => usage.Reads > usage.ReadsBeforeWrite).ToArray();

    /// <inheritdoc/>
    public void Dispose() => MachineInspector.ExchangeObserver(_machine, _previous);

    private IEnumerable<uint> Unhandled(Predicate<Usage> selected)
    {
        for (uint address = RegisterMap.First; address <= RegisterMap.Last; address++)
        {
            Usage usage = _usage[address - RegisterMap.First];
            if (usage.Reads > 0 && !usage.Provided && selected(usage) && !_registers.HasHandler(address))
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
        if (!usage.Written)
        {
            usage.ReadsBeforeWrite++;
        }
        usage.Provided |= value != usage.Stored;
    }

    private struct Usage
    {
        public long Reads;
        public long ReadsBeforeWrite;
        public ulong FirstFrame;
        public ushort Stored;
        public bool Written;
        /// <summary>Whether a read returned something firmware did not write.</summary>
        public bool Provided;
    }
}
