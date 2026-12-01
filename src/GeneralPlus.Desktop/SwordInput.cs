// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

/// <summary>The board's sword identity contacts and two-phase insertion encoder.</summary>
internal sealed class SwordInput
{
    private readonly SwordProfile _profile;
    public int MaximumDepth => _profile.MaximumDepth;
    private ulong _nextEdge;
    private ulong _lastCycles;
    private bool _present;

    public int Sword { get; private set; } = 1;
    public int Depth { get; private set; }
    public int TargetDepth { get; private set; }
    public bool CanChangeSword => !_present && Depth == 0 && TargetDepth == 0;

    public SwordInput(SwordProfile profile)
    {
        _profile = profile;
    }

    public bool SelectSword(int sword)
    {
        if (sword < 1 || sword > _profile.Identities.Length || !CanChangeSword)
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
            _nextEdge = cycles + Gpl951xx.FrameCycles * (ulong)_profile.EntryFrames;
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
            _nextEdge = cycles + Gpl951xx.FrameCycles * (ulong)_profile.EntryFrames;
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
        _nextEdge = cycles + Gpl951xx.TimebaseHz / (ulong)_profile.TransitionsPerSecond;
    }

    private void ApplyPins(Gpl951xx machine)
    {
        int identity = _present ? _profile.Identities[Sword - 1].Value : 0;
        int phase = _profile.Phases[Depth % _profile.Phases.Length];
        for (int bit = 0; bit < 2; bit++)
        {
            _profile.IdentityPins[bit].Apply(machine, (identity & (1 << bit)) != 0);
        }
        for (int bit = 0; bit < 2; bit++)
        {
            _profile.EncoderPins[bit].Apply(machine, (phase & (1 << bit)) != 0);
        }
    }
}
