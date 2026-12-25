// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    // The flash bank later reads use.
    private const uint BankSwitchRegister = 0x7810;
    // The sound channel status in the sound processor's control bank.
    private const uint SoundStatusOffset = MemoryBus.SoundStatusRegister - 0x7b80;

    private readonly ChipLoopFastForward _loops;

    /// <inheritdoc/>
    public ulong SkippedLoopInstructions => _loops.SkippedInstructions;

    /// <inheritdoc/>
    public LoopRecordingStatistics LoopRecordings => _loops.Recordings;

    /// <summary>What <see cref="LoopFastForward"/> must know about this chip.</summary>
    /// <remarks>
    /// <para>
    /// Some firmware toggles a GPIO output on every pass, a heartbeat on a
    /// pin nothing modelled reads. Without a motion sensor on the GPIO pins, a
    /// data write only sets the port's latch, so it has no effect beyond that
    /// word, which may be a toggle.
    /// </para>
    /// <para>
    /// Audio sample ticks inside skipped time run afterwards as one batch. That
    /// is exact only while the sound processor reads no word the iteration
    /// changes, so its next such read is one more edge
    /// (<see cref="ISoundProcessor.TicksSafeToBatch"/>). Sound drivers also poll
    /// the channel status inside waits. It changes at sample ticks, but only
    /// when a playing channel stops, which the sound processor bounds the same
    /// way; an iteration reading it is accepted when the status is equal at both
    /// ends.
    /// </para>
    /// </remarks>
    private sealed class ChipLoopFastForward(Gpl951xx machine)
        : LoopFastForward(machine.Cpu, machine._memory, MemoryLayout.BootRomStart, new LoopValueFlow(MemoryLayout, MemoryLayout.BootRomStart))
    {
        // Master ticks per audio sample.
        private const ulong SampleTicks = 1000;

        // GPIO ports A-F: eight words each, the data register first, its output
        // latch after it and the key-change latch six words in.
        private static readonly LatchedPort[] GpioPorts =
        [
            GpioPort(0x7860), GpioPort(0x7868), GpioPort(0x7870), GpioPort(0x7878), GpioPort(0x7880), GpioPort(0x7888)
        ];

        private bool _readsSoundStatus;
        // Whether the iteration selected another flash bank, even if it restored it.
        private bool _changesBank;
        // Sound channel status when the recording started; sample memory reads
        // for the status bound, allocated once.
        private ushort _startSoundStatus;
        private StableWordReader? _stableSampleReader;

        protected override ulong NextVisibleEdge => machine._nextVisibleEventTime;

        // A motion sensor may use the GPIO pins, so then writes to them have effects.
        protected override ReadOnlySpan<LatchedPort> LatchedPorts => machine.MotionWiring?.Pins is null ? GpioPorts : [];

        protected override bool OperandsKnown => !_changesBank;

        protected override ushort Peek(uint address) => machine.Bus.Peek(address);

        protected override void Observe(IBusAccessObserver? observer)
        {
            machine.Bus.AccessObserver = observer;
            // The observer must see RAM reads and writes, so they go through the bus.
            machine.Cpu.DirectRamWrites = observer is null;
            if (observer is null)
            {
                machine.Cpu.ResumeDirectRamReads();
            }
            else
            {
                machine.Cpu.SuspendDirectRamReads();
            }
        }

        protected override void OnRecordingStarted()
        {
            _readsSoundStatus = false;
            _changesBank = false;
            _startSoundStatus = machine.Sound.ReadControl(SoundStatusOffset);
        }

        protected override bool IsConclusive()
        {
            // Otherwise a channel stopped during the iteration.
            return !_readsSoundStatus || machine.Sound.ReadControl(SoundStatusOffset) == _startSoundStatus;
        }

        protected override long CyclesUntilLimit(out bool reachesVisibleEdge)
        {
            ulong visibleEdge = machine._nextVisibleEventTime;
            ulong soundEdge = SoundBatchEdge();
            reachesVisibleEdge = soundEdge >= visibleEdge;
            ulong edge = Math.Min(visibleEdge, soundEdge);
            return edge <= machine.Cycles
                ? 0
                : (long)machine.CpuCyclesUntil(edge - machine.Cycles) - machine.Cpu.PendingCycles;
        }

        protected override void OnSkipped()
        {
            // Skipped time may pass audio sample ticks, which nothing in the loop
            // observes; process them now in one batch.
            if (machine.Cpu.PendingCycles >= machine.Cpu.EventCycleBudget)
            {
                machine.UpdateMachineTime();
            }
        }

        protected override bool RepeatsRegisterRead(uint address)
        {
            if (address == MemoryBus.SoundStatusRegister)
            {
                // Bounded separately: see SoundBatchEdge.
                _readsSoundStatus = true;
                return true;
            }
            return IsEdgeStableRegister(address);
        }

        /// <remarks>
        /// Registers whose writes, in this model, only store the value. The
        /// watchdog is not emulated, so clearing it has no effect; modelling it
        /// must remove it from this set. The bank switch only selects the flash
        /// bank later reads use, so an iteration that ends with it unchanged and
        /// writes it the same value every time repeats. A GPIO data or buffer
        /// write without a motion sensor only sets the latch.
        /// </remarks>
        protected override bool RepeatsRegisterWrite(uint address, ushort old, ushort value)
        {
            if (address == BankSwitchRegister)
            {
                _changesBank |= value != old;
                return true;
            }
            return address == 0x780b // P_WatchDog_Clear
                || address is >= 0x79f0 and <= 0x79f2 // RTC request parameters: only the request reads them
                || (machine.MotionWiring?.Pins is null && address is >= 0x7860 and < 0x7890 && (address & 7) is 0 or 1);
        }

        /// <summary>
        /// Machine time of the first sample tick that skipped time cannot defer:
        /// one that may read a word the iteration changes or, if the iteration
        /// reads the channel status, may change that status.
        /// </summary>
        /// <remarks>
        /// Skipped sample ticks run afterwards in one batch, when RAM holds the
        /// values of the last iteration (counters advanced, temporary stack words
        /// restored). Stepping would have run each tick among the iterations, so
        /// a tick reading such a word could see another value. Channels only clear
        /// status bits on their own, so a status equal at both ends of the
        /// iteration held throughout it.
        /// </remarks>
        private ulong SoundBatchEdge()
        {
            if (machine._nextVisibleEventTime <= machine._nextSample)
            {
                return machine._nextSample;
            }
            ulong span = (machine._nextVisibleEventTime - machine._nextSample) / SampleTicks + 1;
            _stableSampleReader ??= ReadStableSampleWord;
            int ticks = machine.Sound.TicksSafeToBatch((int)Math.Min(span, int.MaxValue), _readsSoundStatus, _stableSampleReader);
            return machine._nextSample + (ulong)ticks * SampleTicks;
        }

        /// <summary>
        /// Memory words the recorded iteration cannot change: flash, unless it
        /// is banked and the iteration switches banks, and RAM it never writes.
        /// </summary>
        private bool ReadStableSampleWord(uint address, out ushort value)
        {
            address &= MemoryBus.AddressMask;
            value = 0;
            if (address >= 0x9000)
            {
                if (address >= 0x200000 && _changesBank)
                {
                    return false;
                }
                value = machine.Bus.ReadDevice(address);
                return true;
            }
            if (address < 0x7000 && !Wrote(address))
            {
                value = machine._memory[address];
                return true;
            }
            return false;
        }

        protected override bool ReadsClock(uint address, ushort value, out uint data, out int shift)
        {
            uint register = machine._memory[RtcAddress];
            data = RtcReadData;
            shift = (int)(register - RealTimeClock.FirstCounterRegister) * 8;
            // Bit 0 would write, bit 1 reads.
            return address == RtcRequest && (value & 3) == 2
                && (byte)register == register
                && register is >= RealTimeClock.FirstCounterRegister and <= RealTimeClock.LastCounterRegister;
        }

        protected override ulong ClockCountAfter(long cycles)
        {
            ulong ticks = ((ulong)cycles * TimebaseHz + machine._cpuClockRemainder) / machine._cpuClockDenominator;
            return machine.Rtc.TicksAfter(machine.Cycles + ticks - machine._peripheralTime);
        }

        protected override long CyclesUntilClock(ulong count)
        {
            ulong time = machine._peripheralTime + machine.Rtc.CyclesUntilTicks(count - machine.Rtc.Ticks);
            return time <= machine.Cycles ? 0 : (long)machine.CpuCyclesUntil(time - machine.Cycles);
        }

        private static LatchedPort GpioPort(uint data)
        {
            return new LatchedPort(data, data + 1, data + 6);
        }
    }
}
