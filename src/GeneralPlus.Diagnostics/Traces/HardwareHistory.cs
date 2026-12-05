// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Diagnostics.Traces;

public sealed class HardwareHistory : IDisposable
{
    private readonly Gpl951xx _machine;
    private readonly Action<uint, ushort, bool>? _previous;
    private readonly Queue<HardwareEvent> _events = new();
    private readonly int _capacity;

    public HardwareHistory(Gpl951xx machine, int capacity = 256)
    {
        _machine = machine;
        _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        _previous = machine.Bus.RegisterAccessed;
        machine.Bus.RegisterAccessed = Observe;
    }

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

    public void Dispose() => _machine.Bus.RegisterAccessed = _previous;
}
