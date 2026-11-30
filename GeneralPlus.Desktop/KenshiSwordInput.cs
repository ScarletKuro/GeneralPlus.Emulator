// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

/// <summary>The board's sword identity contacts and two-phase insertion encoder.</summary>
internal sealed class KenshiSwordInput
{
    public const int MaximumDepth = 36;
    private static readonly int[] Phases = [0, 2, 3, 1];
    private static readonly int[] Identities = [3, 1, 2];
    private ulong _nextEdge;
    private ulong _lastCycles;
    private bool _present;

    public int Sword { get; private set; } = 1;
    public int Depth { get; private set; }
    public int TargetDepth { get; private set; }
    public bool CanChangeSword => !_present && Depth == 0 && TargetDepth == 0;

    public bool SelectSword(int sword)
    {
        if (sword < 1 || sword > 3 || !CanChangeSword)
        {
            return false;
        }
        Sword = sword;
        return true;
    }

    public void MoveTo(int depth)
    {
        TargetDepth = Math.Clamp(depth, 0, MaximumDepth);
    }

    public void Stop()
    {
        TargetDepth = Depth;
    }

    public void Reset(Gpl951xx machine)
    {
        Depth = 0;
        TargetDepth = 0;
        _present = false;
        _nextEdge = 0;
        _lastCycles = 0;
        ApplyPins(machine);
    }

    public void Sample(Gpl951xx machine, ulong cycles)
    {
        if (cycles < _lastCycles)
        {
            _nextEdge = cycles + Gpl951xx.FrameCycles * 3;
            ApplyPins(machine);
        }
        _lastCycles = cycles;
        if (_present && Depth == 0 && TargetDepth == 0)
        {
            _present = false;
            ApplyPins(machine);
            return;
        }
        if (!_present && TargetDepth > 0)
        {
            _present = true;
            ApplyPins(machine);
            // Identity contacts engage before the encoder. Allow the firmware's
            // normal frame scanner to enable both external interrupt inputs.
            _nextEdge = cycles + Gpl951xx.FrameCycles * 3;
            return;
        }
        if (Depth == TargetDepth || cycles < _nextEdge)
        {
            return;
        }

        Depth += TargetDepth > Depth ? 1 : -1;
        if (Depth == 0)
        {
            _present = false;
        }
        ApplyPins(machine);
        // Timed sensor edges let the actual ROM count depth and direction.
        // A complete stroke takes 150 ms after the entry contacts settle.
        _nextEdge = cycles + Gpl951xx.ClockHz / 240;
    }

    private void ApplyPins(Gpl951xx machine)
    {
        int identity = _present ? Identities[Sword - 1] : 0;
        machine.SetButton(0, (identity & 1) != 0, port: 0, firstBit: 3);
        machine.SetButton(0, (identity & 2) != 0, port: 0, firstBit: 4);
        int phase = Phases[Depth & 3];
        machine.SetButton(0, (phase & 1) == 0, port: 0, firstBit: 0);
        machine.SetButton(0, (phase & 2) == 0, port: 5, firstBit: 15);
    }
}
