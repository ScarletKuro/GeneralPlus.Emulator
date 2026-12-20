// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>
/// Records the most recent hardware register accesses while attached, for
/// divergence reports; disposing detaches it and restores any previous observer.
/// </summary>
public sealed class HardwareHistory : IDisposable
{
    private readonly Gpl951xx _machine;
    private readonly Action<uint, ushort, bool>? _previous;
    private readonly Queue<HardwareEvent> _events = new();
    private readonly int _capacity;

    /// <summary>Starts recording the last <paramref name="capacity"/> register accesses of <paramref name="machine"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is not positive.</exception>
    public HardwareHistory(Gpl951xx machine, int capacity = 256)
    {
        _machine = machine;
        _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        _previous = machine.Bus.RegisterAccessed;
        machine.Bus.RegisterAccessed = Observe;
    }

    /// <summary>The recorded accesses, oldest first; their program counter is unknown.</summary>
    public HardwareEvent[] Events => _events.ToArray();

    private void Observe(uint address, ushort value, bool write)
    {
        _previous?.Invoke(address, value, write);
        if (_events.Count == _capacity)
        {
            _events.Dequeue();
        }
        // PC is kept in a CPU local between scheduler callbacks; do not report a stale instruction address.
        _events.Enqueue(new HardwareEvent(_machine.Cycles, null, address, value, write));
    }

    /// <summary>Stops recording and restores the previous register observer.</summary>
    public void Dispose() => _machine.Bus.RegisterAccessed = _previous;
}
