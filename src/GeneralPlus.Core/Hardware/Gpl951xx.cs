// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp.
// GPL951xx reference copyright David Haywood, Ryan Holtz, Jonathan Gevaryahu.
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Audio;
using GeneralPlus.Core.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Hardware;

/// <summary>Cycle-driven SoC integration with video, DAC and the reference SPG sound engine.</summary>
public sealed partial class Gpl951xx
{
    // Fixed master ticks, independent of the firmware-selected CPU frequency.
    public const ulong TimebaseHz = 48000000;
    public const ulong FrameCycles = TimebaseHz / 30;
    public const int SampleRate = 48000;

    private readonly ushort[] _memory;
    private readonly ISoundProcessor _sound;
    private readonly ulong[] _timerPhases = new ulong[8];
    private readonly ulong[] _timebasePhases = new ulong[3];
    private readonly Queue<ushort>[] _dacFifos = [new(), new()];
    private readonly short[] _dac = new short[2];
    private readonly bool[] _dmaLatched = new bool[2];
    private ulong _nextFrame;
    private ulong _nextSample;
    private uint _rng = 0x951;
    private readonly ulong _romIdentity;

    public MemoryBus Bus { get; }
    public UnspCpu Cpu { get; }
    public VideoRenderer Video { get; }
    public ISoundProcessor Sound
    {
        get
        {
            return _sound;
        }
    }
    public uint[] Pixels { get; private set; } = new uint[128 * 128];
    public RealTimeClock Rtc { get; } = new();
    public ushort[] Buttons { get; } = new ushort[6];
    public ushort[] Adc { get; } = new ushort[6];
    public List<short> Audio { get; } = new();
    public ulong Cycles { get; private set; }
    public ulong Instructions
    {
        get => Cpu.InstructionCount;
        private set => Cpu.InstructionCount = value;
    }

    /// <summary>Instructions fetched from game code (0x9000 and above).</summary>
    public ulong RomInstructions
    {
        get => Cpu.RomInstructionCount;
        private set => Cpu.RomInstructionCount = value;
    }
    public ulong Frames { get; private set; }
    public ulong AudioWrites { get; private set; }
    public bool Sleeping
    {
        get => _sleeping;
        private set
        {
            _sleeping = value;
            // A halted CPU stops executing at the end of the current instruction.
            Cpu.StopRequested |= value;
        }
    }

    private bool _sleeping;
    public BootMode BootMode { get; }
    public Action? RenderFrame { get; set; }
    // Host peripherals can supply timed pin changes on the existing 48 kHz
    // sample clock. The callback and external signals are not checkpoint state.
    public Action<ulong>? SampleInputs
    {
        get => _sampleInputs;
        set
        {
            // Sample ticks become visible to the CPU while a callback is set.
            SynchronizePeripherals();
            _sampleInputs = value;
            ScheduleNextEvent();
        }
    }

    private Action<ulong>? _sampleInputs;

    public Gpl951xx(
        ReadOnlySpan<byte> bootRom = default,
        ReadOnlySpan<byte> flashImage = default,
        ISoundProcessor? sound = null,
        BootMode bootMode = BootMode.ReferenceRom)
    {
        if (!Enum.IsDefined(bootMode))
        {
            throw new ArgumentOutOfRangeException(nameof(bootMode));
        }
        if (bootMode == BootMode.Independent && !bootRom.IsEmpty)
        {
            throw new ArgumentException("Independent boot does not accept vendor boot ROM bytes.", nameof(bootRom));
        }
        BootMode = bootMode;
        Bus = new MemoryBus(bootRom, flashImage);
        ulong bootHash = bootMode == BootMode.Independent
            ? IndependentBoot.ReferenceBootHash
            : PersistenceHash.Compute(bootRom);
        _romIdentity = PersistenceHash.Compute(flashImage, bootHash);
        _memory = Bus.Memory;
        _sound = sound ?? new SpgSoundProcessor(Bus.ReadDevice);
        Cpu = new UnspCpu(Bus.Read, Bus.Write);
        // RAM and the XIP flash image have no access side effects; the CPU reads
        // them directly. Flash is mapped as the exact array the bus reads.
        if (!MemoryMarshal.TryGetArray(Bus.Flash.Data, out ArraySegment<byte> flash)
            || flash.Offset != 0 || flash.Count != flash.Array!.Length)
        {
            throw new InvalidOperationException("The SPI flash image must be backed by a whole array.");
        }
        Cpu.MapDirectMemory(_memory, flash.Array);
        Cpu.MemoryRegion = address => address < 0x2800 ? 0 : address < 0x9000 ? 1 : 2;
        Video = new VideoRenderer(Bus.ReadDevice)
        {
            MemoryAddressMask = 0x0fffffff
        };
        Cpu.InterruptAcknowledged = line =>
        {
            if (line == UnspCpu.Irq0Line + 4)
            {
                Cpu.SetInterruptLine(line, false);
            }
        };
        Bus.ReadPeripheral = ReadPeripheral;
        Bus.WritePeripheral = WritePeripheral;
        Bus.PrepareRegisterRead = PrepareRegisterRead;
        Bus.PrepareRegisterWrite = PrepareRegisterWrite;
        Array.Fill(Adc, ushort.MaxValue);
        Reset();
    }

    public void Reset()
    {
        Bus.Reset();
        _memory[0x7817] = PllSelectionResetValue;
        ResetMotionBus();
        Video.Reset();
        Array.Fill(Pixels, 0xff000000u);
        Array.Clear(_timerPhases);
        Array.Clear(_timebasePhases);
        Array.Clear(_dac);
        Array.Clear(_dmaLatched);
        foreach (Queue<ushort> fifo in _dacFifos)
        {
            fifo.Clear();
        }

        Cycles = 0;
        _peripheralTime = 0;
        Instructions = 0;
        RomInstructions = 0;
        Frames = 0;
        AudioWrites = 0;
        _cpuClockRemainder = 0;
        _cpuClockDenominator = CpuClockHz;
        Cpu.PendingCycles = 0;
        Cpu.ClockChangePending = false;
        CancelLoopRecording();
        _loopRetryAfter.Clear();
        _loopTarget = uint.MaxValue;
        SkippedLoopInstructions = 0;
        Sleeping = false;
        Waiting = false;
        MicrophoneSample = 0;
        _nextFrame = FrameCycles;
        _nextSample = 1000;
        Rtc.ResetPhase();
        _sound.Reset();
        Audio.Clear();
        _inputDefaults.CopyTo(Buttons, 0);
        Cpu.Reset();
        if (BootMode == BootMode.Independent)
        {
            IndependentBoot.Start(this);
        }
        UpdateBootRegionState();
        ScheduleNextEvent();
    }

    public void RunFrame()
    {
        Audio.Clear();
        // The frame boundary is a scheduled event, so peripheral time reaches
        // it exactly when the CPU crosses it.
        Cpu.BeginExecution();
        try
        {
            while (Cycles < _nextFrame)
            {
                if (Waiting || Sleeping)
                {
                    AdvanceIdle(_nextFrame - Cycles);
                    continue;
                }

                Cpu.Run(this, observeLoops: true);
            }
            // Interrupt entry after the crossing instruction can leave cycles
            // pending; the host observes the frame at the fully elapsed time.
            SynchronizePeripherals();
        }
        finally
        {
            // The host sees architectural registers between frames.
            Cpu.EndExecution();
        }

        UpdateInterrupts();
        Render();
        RenderFrame?.Invoke();
        Frames++;
        _nextFrame = unchecked(_nextFrame + FrameCycles);
    }

    public void AdvanceRtcSeconds(ulong seconds)
    {
        SynchronizePeripherals();
        if (Rtc.AdvanceSeconds(seconds, Sleeping))
        {
            Wake();
        }
        ScheduleNextEvent();
    }

    public void Render()
    {
        if (_lcd is not null)
        {
            _lcd.Render(Pixels, PixelWidth, PixelHeight);
        }
        else
        {
            Video.Render(Bus.Memory, Bus.Palette, Bus.Sprites, Pixels, PixelWidth, PixelHeight);
        }
    }

    public void SetButton(int button, bool down, int port = 1, int firstBit = 1)
    {
        if (port < 0 || port >= 6 || button < 0 || button >= 16
            || firstBit < 0 || firstBit >= 16 || firstBit + button >= 16)
        {
            return;
        }

        ushort mask = (ushort)(1u << (firstBit + button));
        ushort previous = Buttons[port];
        if (down)
        {
            Buttons[port] &= (ushort)~mask;
        }
        else
        {
            Buttons[port] |= mask;
        }

        UpdateExternalInterrupts(port, previous);

        if (((previous ^ Buttons[port]) & mask) != 0 && (_memory[0x7867 + port * 8] & mask) != 0)
        {
            ushort flag = port == 1 ? (ushort)(mask << 8) : mask;
            int group = port switch
            {
                0 or 1 => 0,
                2 => 1,
                4 => 2,
                5 => 3,
                _ => -1
            };
            if (group < 0)
            {
                return;
            }
            int status = 0x78ab + group;
            int enable = 0x78a7 + group;
            _memory[status] |= flag;
            if (Sleeping && (_memory[enable] & flag) != 0)
            {
                Wake();
            }
        }
    }

    private void Wake(ushort keyFlags = 0)
    {
        Sleeping = false;
        _memory[0x78ab] |= keyFlags;
    }
}
