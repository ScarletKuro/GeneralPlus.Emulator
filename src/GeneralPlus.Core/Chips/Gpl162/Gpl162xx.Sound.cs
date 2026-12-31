// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// Sound output: the sound processor GPL951xx also has, and two DAC channels
/// whose FIFOs software or DMA fills. Both catch up with the CPU one output
/// sample at a time, whenever firmware can observe them.
/// </summary>
public sealed partial class Gpl162xx
{
    private const int CyclesPerSample = ClockHz / PcmFormat.SampleRate;
    // Channels 0-15 from 0x7b80, channels 16-31 from 0x7ba0.
    private const uint SoundControls = 0x7b80;
    private const uint UpperSoundControls = 0x7ba0;
    private const uint SoundControlsEnd = 0x7bbf;
    private const uint DacControlA = 0x78f0;
    private const uint DacControlB = 0x78f8;
    private const uint DacGain = 0x78fb;
    private const int DacDischarged = 0x0100;
    private const int DacCharged = 0x1000;
    private const int DacData = 1;
    private const int DacFifo = 2;
    private const ushort FixedDacRate = 0x0400;
    private const int DacTimer = 4;
    private static readonly int[] FixedDacRates = [44100, 48000, 32000, 22050, 24000, 16000, 11250, 12000, 8000];
    private readonly SpgSoundProcessor _sound;
    private readonly DacChannel _dacA = new();
    private readonly DacChannel _dacB = new();
    private long _soundTime;
    // Time towards the next DAC clock, in the units of DacClock.
    private long _dacPhase;

    private void MapSoundRegisters(RegisterMap map)
    {
        const RegisterTiming timing = RegisterTiming.ReadsCurrentTime
            | RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges;
        map.Declare(SoundControls, SoundControlsEnd, timing);
        map.MapRead(SoundControls, SoundControlsEnd, address => _sound.ReadControl(address - SoundControls));
        map.MapWrite(SoundControls, SoundControlsEnd, (address, _, value) => _sound.WriteControl(address - SoundControls, value));
        map.Declare(0x7c00, 0x7fff, timing);
        map.MapRead(0x7c00, 0x7dff, address => _sound.ReadRegister(address - 0x7c00));
        map.MapWrite(0x7c00, 0x7dff, (address, _, value) => _sound.WriteRegister(address - 0x7c00, value));
        map.MapRead(0x7e00, 0x7fff, address => _sound.ReadPhaseRegister(address - 0x7e00));
        map.MapWrite(0x7e00, 0x7fff, (address, _, value) => _sound.WritePhaseRegister(address - 0x7e00, value));

        MapDacRegisters(map, DacControlA, _dacA, timing);
        MapDacRegisters(map, DacControlB, _dacB, timing);
        // Undocumented. Firmware that clears channel A's control waits here for bit 8, and firmware
        // that sets bit 12 there, with or without enabling the channel, waits for it to clear.
        // The time the real output takes to follow is unknown; it follows at once.
        map.MapRead(DacGain, address => (ushort)((_memory[address] & ~DacDischarged)
            | ((_dacA.Control & DacCharged) == 0 ? DacDischarged : 0)));
    }

    private void MapDacRegisters(RegisterMap map, uint control, DacChannel channel, RegisterTiming timing)
    {
        map.Declare(control, control + DacFifo, timing);
        map.MapRead(control, _ => channel.Control);
        map.MapWrite(control, (_, _, value) => WriteDacControl(channel, value));
        map.MapWrite(control + DacData, (_, _, value) => channel.Write(value));
        map.MapRead(control + DacFifo, _ => channel.Status);
        map.MapWrite(control + DacFifo, (_, _, value) => channel.WriteStatus(value));
    }

    private void WriteDacControl(DacChannel channel, ushort value)
    {
        bool wasFixed = UsesFixedDacRate;
        channel.WriteControl(value);
        if (UsesFixedDacRate != wasFixed)
        {
            _dacPhase = 0;
        }
    }

    /// <summary>
    /// Start the DACs' clock again after timer E restarts or counts another
    /// source: time towards an overflow of the old setting means nothing to the new one.
    /// </summary>
    private void RestartDacTimerClock()
    {
        if (!UsesFixedDacRate)
        {
            _dacPhase = 0;
        }
    }

    // Channel A's control selects the clock of both.
    private bool UsesFixedDacRate => (_dacA.Control & FixedDacRate) != 0;

    private void ResetSound()
    {
        _sound.Reset();
        _dacA.Reset();
        _dacB.Reset();
        _soundTime = 0;
        _inputsRestUntil = 0;
        _dacPhase = 0;
        Audio.Clear();
    }

    private static bool IsDacData(uint address) => address is DacControlA + DacData or DacControlB + DacData;

    /// <summary>Produce the output samples due since the last call.</summary>
    private void AdvanceSound()
    {
        while (_soundTime + CyclesPerSample <= Cpu.PendingCycles)
        {
            _soundTime += CyclesPerSample;
            SampleInputs?.Invoke((ulong)_soundTime);
            _sound.Tick();
            AdvanceDacs();
            // Channel A plays on both sides while B is off.
            int left = _dacA.Sample + _sound.LeftSample;
            int right = (_dacB.Enabled ? _dacB : _dacA).Sample + _sound.RightSample;
            Audio.Add((short)Math.Clamp(left, short.MinValue, short.MaxValue));
            Audio.Add((short)Math.Clamp(right, short.MinValue, short.MaxValue));
            _soundRecorder?.EndSample(left - _sound.LeftSample, right - _sound.RightSample, left, right);
        }
    }

    private void AdvanceDacs()
    {
        (long rate, long period) = DacClock();
        if (rate == 0)
        {
            return;
        }
        _dacPhase += CyclesPerSample * rate;
        while (_dacPhase >= period)
        {
            _dacPhase -= period;
            // Channel A's control selects the sample format of both.
            ClockDac(_dacA, DacControlA + DacData);
            ClockDac(_dacB, DacControlB + DacData);
        }
    }

    private void ClockDac(DacChannel channel, uint data)
    {
        if (!channel.Enabled)
        {
            return;
        }
        channel.Clock(_dacA.Signed);
        while (channel.HasRoom && _dma.TryTakeWord(data, out ushort word))
        {
            channel.Write(word);
        }
        channel.UpdateEmptyFlag();
    }

    /// <summary>
    /// The clock both DACs share: a selected fixed rate, or every second
    /// overflow of timer E. The period is in CPU cycles times the rate.
    /// </summary>
    /// <remarks>
    /// Firmware's timer values for its 8-32 kHz streams give twice those rates
    /// at the 96 MHz system clock, which its own carrier timing confirms.
    /// </remarks>
    private (long Rate, long Period) DacClock()
    {
        if (UsesFixedDacRate)
        {
            int selection = _dacA.Control & 15;
            return (selection < FixedDacRates.Length ? FixedDacRates[selection] : 0, ClockHz);
        }
        uint control = TimerControl(DacTimer);
        return (TimerRate(control), 2 * TimerPeriod(control));
    }

    /// <summary>Time of the first output sample that can raise a sound or DAC interrupt; never later than the real one.</summary>
    private long NextSoundEdge()
    {
        long samples = _sound.TicksUntilInterrupt();
        if (SampleInputs is not null)
        {
            samples = Math.Min(samples, SamplesUntilInputChange());
        }
        (long rate, long period) = DacClock();
        long clocks = Math.Min(ClocksUntilDacEdge(_dacA, DacControlA + DacData),
            ClocksUntilDacEdge(_dacB, DacControlB + DacData));
        if (rate != 0 && clocks != long.MaxValue)
        {
            samples = Math.Min(samples, Math.Max(((clocks * period) - _dacPhase) / (CyclesPerSample * rate), 1));
        }
        return _soundTime + (samples * CyclesPerSample);
    }

    /// <summary>Samples until the first one on which the input callback may change something.</summary>
    private long SamplesUntilInputChange()
    {
        ulong now = (ulong)_soundTime;
        if (_inputsRestUntil <= now)
        {
            return 1;
        }
        // The next frame is always nearer than a second, which also keeps this from overflowing.
        long rest = (long)Math.Min(_inputsRestUntil - now, ClockHz);
        return (rest + CyclesPerSample - 1) / CyclesPerSample;
    }

    private long ClocksUntilDacEdge(DacChannel channel, uint data)
    {
        if (!channel.Enabled)
        {
            return long.MaxValue;
        }
        long words = _dma.PacedWordsLeft(data);
        return words != 0 ? Math.Max(words - channel.Room, 1) : channel.ClocksUntilEmptyFlag();
    }
}
