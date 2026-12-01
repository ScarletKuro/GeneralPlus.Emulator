// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp.
// GPL951xx reference copyright David Haywood, Ryan Holtz, Jonathan Gevaryahu.
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Audio;
using GeneralPlus.Core.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Hardware;

/// <summary>Cycle-driven SoC integration with video, DAC and the reference SPG sound engine.</summary>
public sealed partial class Gpl951xx
{
    public const ulong ClockHz = 48000000;
    public const ulong FrameCycles = ClockHz / 30;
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
    public ulong Instructions { get; private set; }
    public ulong RomInstructions { get; private set; }
    public ulong Frames { get; private set; }
    public ulong AudioWrites { get; private set; }
    public bool Sleeping { get; private set; }
    public BootMode BootMode { get; }
    public Action? RenderFrame { get; set; }
    // Host peripherals can supply timed pin changes on the existing 48 kHz
    // sample clock. The callback and external signals are not checkpoint state.
    public Action<ulong>? SampleInputs { get; set; }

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
        Array.Fill(Adc, ushort.MaxValue);
        Reset();
    }

    public void Reset()
    {
        Bus.Reset();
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
        Instructions = 0;
        RomInstructions = 0;
        Frames = 0;
        AudioWrites = 0;
        Sleeping = false;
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
    }

    public void Advance(ulong count)
    {
        Cycles = unchecked(Cycles + count);
        if (Cycles % FrameCycles >= FrameCycles / 10)
        {
            _memory[0x7063] &= 0xfffe;
        }
        if (Rtc.AdvanceCycles(count, Sleeping))
        {
            Wake();
        }

        // Preserve the reference's bulk advance order: RTC, timers, timebases,
        // sample clocks, then IRQ levels. Do not interleave these by host time.
        AdvanceTimers(count);
        AdvanceTimebases(count);
        while (Cycles >= _nextSample)
        {
            SampleInputs?.Invoke(_nextSample);
            _sound.Tick();
            int left = _dac[0] + _sound.LeftSample;
            int right = _dac[1] + _sound.RightSample;
            Audio.Add((short)Math.Clamp(left, short.MinValue, short.MaxValue));
            Audio.Add((short)Math.Clamp(right, short.MinValue, short.MaxValue));
            _nextSample = unchecked(_nextSample + 1000);
        }

        UpdateInterrupts();
    }

    public void RunFrame()
    {
        Audio.Clear();
        while (Cycles < _nextFrame)
        {
            if (Sleeping)
            {
                Advance(Math.Min(1000UL, _nextFrame - Cycles));
                continue;
            }

            uint pc = Cpu.ProgramCounter;
            if (BootMode == BootMode.Independent && pc >= 0x8000 && pc < 0x9000
                && _memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0)
            {
                // A native checkpoint may supply its existing BIOS memory.
                // Fresh independent startup has no BIOS instructions to run.
                throw new NotSupportedException($"Independent BIOS has no runtime service at word address {pc:x4}. "
                    + "Use the reference ROM mode for software that requires vendor BIOS services.");
            }
            Instructions++;
            if (pc >= 0x9000)
            {
                RomInstructions++;
            }

            Advance((ulong)Cpu.Step());
        }

        if ((_memory[0x7062] & 1) != 0)
        {
            _memory[0x7063] |= 0x801;
        }

        UpdateInterrupts();
        Render();
        RenderFrame?.Invoke();
        Frames++;
        _nextFrame = unchecked(_nextFrame + FrameCycles);
    }

    public void AdvanceRtcSeconds(ulong seconds)
    {
        if (Rtc.AdvanceSeconds(seconds, Sleeping))
        {
            Wake();
        }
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
