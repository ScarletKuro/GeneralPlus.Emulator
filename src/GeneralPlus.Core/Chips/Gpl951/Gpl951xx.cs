// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp.
// GPL951xx reference copyright David Haywood, Ryan Holtz, Jonathan Gevaryahu.
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals;
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl951;

/// <summary>Cycle-driven SoC integration with video, DAC and the reference SPG sound engine.</summary>
public sealed partial class Gpl951xx : IAccessoryMachine
{
    /// <summary>
    /// Rate of the fixed master tick that machine time is counted in,
    /// independent of the firmware-selected CPU frequency.
    /// </summary>
    public const ulong TimebaseHz = 48000000;

    /// <summary>Master ticks in one host frame: <see cref="RunFrame"/> advances 1/30 second.</summary>
    public const ulong FrameCycles = TimebaseHz / 30;

    /// <summary>
    /// Where the GPL951xx places the memory its CPU maps directly: internal RAM
    /// below 0x7000 (the hardware registers follow, up to 0x7fff), the boot ROM
    /// at 0x8000-0x8fff and the XIP flash window from 0x9000 to 0x1fffff. The
    /// reset vector is the boot ROM's last word (MAME: boot vector base 0x8ff8).
    /// </summary>
    public static UnspMemoryLayout MemoryLayout { get; } = new(0x7000, 0x8000, 0x9000, 0x9000, 0x200000, 0x8fff);

    private readonly ushort[] _memory;
    private readonly ulong[] _timerPhases = new ulong[8];
    private readonly ulong[] _timebasePhases = new ulong[3];
    private readonly Queue<ushort>[] _dacFifos = [new(), new()];
    private readonly short[] _dac = new short[2];
    private readonly DmaController _dma;
    private ulong _nextFrame;
    // Master ticks between two audio samples.
    private const ulong SampleTicks = 1000;
    private ulong _nextSample;
    private ulong _inputsRestUntil;
    private readonly RandomNumberGenerator _random;
    private readonly ulong _romIdentity;

    /// <summary>Memory bus with RAM, hardware registers, boot ROM and the SPI flash the CPU and DMA access.</summary>
    public MemoryBus Bus { get; }

    /// <summary>The unSP CPU core executing firmware from the bus.</summary>
    public UnspCpu Cpu { get; }

    /// <summary>The internal PPU that renders tilemaps and sprites when no external LCD is configured.</summary>
    public VideoRenderer Video { get; }

    /// <summary>Sound engine behind the 0x7b80-0x7fff register banks, ticked on the 48 kHz sample clock.</summary>
    public ISoundProcessor Sound { get; }

    /// <summary>
    /// The last rendered frame as 0xAARRGGBB pixels, <see cref="PixelWidth"/> by
    /// <see cref="PixelHeight"/>; replaced when the display size changes.
    /// </summary>
    public uint[] Pixels { get; private set; } = new uint[128 * 128];

    /// <summary>The battery-backed real-time clock, whose counter and registers survive a reset.</summary>
    public RealTimeClock Rtc { get; } = new();

    /// <summary>
    /// External input levels on the six GPIO ports (A-F), one bit per pin;
    /// a cleared bit is a pressed active-low button.
    /// </summary>
    public ushort[] Buttons { get; } = new ushort[6];

    /// <summary>Host-supplied conversion results for ADC channels 0-5; all bits set by default.</summary>
    public ushort[] Adc { get; } = new ushort[6];

    /// <summary>Interleaved left/right samples at <see cref="PcmFormat.SampleRate"/> produced during the last frame.</summary>
    public List<short> Audio { get; } = new();

    /// <summary>Elapsed machine time since reset, in master ticks at <see cref="TimebaseHz"/>.</summary>
    public ulong Cycles { get; private set; }

    /// <summary>CPU instructions executed since reset.</summary>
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

    /// <summary>Host frames completed by <see cref="RunFrame"/> since reset.</summary>
    public ulong Frames { get; private set; }

    /// <summary>Firmware writes to the sound channel registers and DAC data FIFOs since reset.</summary>
    public ulong AudioWrites { get; private set; }

    /// <summary>
    /// Whether the system is halted in its low-power sleep state until a
    /// key, RTC or power-key wake-up source restarts it.
    /// </summary>
    public bool Sleeping
    {
        get;
        private set
        {
            field = value;
            // A halted CPU stops executing at the end of the current instruction.
            Cpu.StopRequested |= value;
        }
    }

    /// <summary>How reset reaches the game's startup code: through a vendor boot ROM or directly.</summary>
    public BootMode BootMode { get; }

    /// <summary>Called at the end of each <see cref="RunFrame"/>, after <see cref="Pixels"/> is rendered.</summary>
    public Action? RenderFrame { get; set; }

    ulong ITimedInputMachine.CyclesPerSecond => TimebaseHz;

    /// <summary>
    /// Host peripheral callback run on each 48 kHz sample tick with the tick's
    /// machine time, so it can supply timed pin changes.
    /// </summary>
    /// <remarks>The callback and the external signals it drives are not checkpoint state.</remarks>
    public Action<ulong>? SampleInputs
    {
        get;
        set
        {
            // Sample ticks can become visible to the CPU while a callback is set.
            SynchronizePeripherals();
            field = value;
            ScheduleNextEvent();
        }
    }

    /// <inheritdoc/>
    public ulong InputsRestUntil
    {
        get => _inputsRestUntil;
        set
        {
            SynchronizePeripherals();
            _inputsRestUntil = value;
            ScheduleNextEvent();
        }
    }

    /// <summary>Build the SoC around a boot ROM and SPI flash image and reset it.</summary>
    /// <param name="bootRom">The 8192-byte vendor boot ROM for <see cref="GeneralPlus.Core.Chips.Gpl951.BootMode.ReferenceRom"/>; must be empty for <see cref="GeneralPlus.Core.Chips.Gpl951.BootMode.Independent"/>.</param>
    /// <param name="flashImage">The SPI/XIP flash image holding the game; empty for no flash.</param>
    /// <param name="sound">Sound engine for the SPU registers; null selects the reference SPG sound processor.</param>
    /// <param name="bootMode">How reset reaches the game's startup code.</param>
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
        _random = new RandomNumberGenerator(_memory);
        _horizontalBlank = new HorizontalBlank(_memory);
        _random.Reset();
        Sound = sound ?? new SpgSoundProcessor(Bus.ReadDevice);
        Sound.IdleChanged = idle => Bus.IdleReadsZero = idle;
        Cpu = new UnspCpu(Bus, MemoryLayout);
        // RAM and the XIP flash image have no access side effects; the CPU reads
        // them directly. Flash is mapped as the exact array the bus reads.
        if (!MemoryMarshal.TryGetArray(Bus.Flash.Data, out ArraySegment<byte> flash)
            || flash.Array is null || flash.Offset != 0 || flash.Count != flash.Array.Length)
        {
            throw new InvalidOperationException("The SPI flash image must be backed by a whole array.");
        }
        Cpu.MapDirectMemory(_memory, flash.Array);
        // Decoded instruction blocks come from flash; writes to their code invalidate them.
        Bus.Flash.ContentsChanged = Cpu.OnFlashChanged;
        Cpu.MemoryRegion = address => address < 0x2800 ? 0 : address < MemoryLayout.FlashStart ? 1 : 2;
        Video = new VideoRenderer(Bus)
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
        _loops = new ChipLoopFastForward(this);
        Bus.Clock = this;
        _dma = new DmaController(_memory, channels: 2, Bus.ReadDevice, Bus.WriteDevice);
        DeclareRegisters();
        Array.Fill(Adc, ushort.MaxValue);
        Reset();
    }

    /// <summary>
    /// Hardware reset: clears RAM, registers, peripherals and counters and
    /// restarts boot. Flash contents, the battery-backed RTC and board input
    /// defaults survive.
    /// </summary>
    public void Reset()
    {
        _debugFrameCompleted = false;
        Bus.Reset();
        _memory[0x7817] = PllSelectionResetValue;
        _memory[BankSwitchRegister] = BankSwitchResetValue;
        ResetMotionBus();
        _spi0Receive.Clear();
        _spi0Command = false;
        _spi0Selected = false;
        RemovableFlash?.Reset();
        _pendingCardBus?.Reset();
        NfcReader?.Reset();
        Video.Reset();
        Array.Fill(Pixels, 0xff000000u);
        Array.Clear(_timerPhases);
        Array.Clear(_timebasePhases);
        Array.Clear(_dac);
        _dma.Reset();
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
        _random.Reset();
        _horizontalBlank.DiscardPicture();
        _cpuClockRemainder = 0;
        _cpuClockDenominator = CpuClockHz;
        Cpu.PendingCycles = 0;
        Cpu.ClockChangePending = false;
        _loops.Reset();
        Sleeping = false;
        Waiting = false;
        MicrophoneSample = 0;
        DiscardMicrophoneConversions();
        CapacitiveTouchMask = 0;
        _nextFrame = FrameCycles;
        _nextSample = SampleTicks;
        _inputsRestUntil = 0;
        Rtc.ResetPhase();
        Sound.Reset();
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

    /// <summary>
    /// Run the machine for <see cref="FrameCycles"/> master ticks, collecting
    /// <see cref="Audio"/>, then render <see cref="Pixels"/> and invoke <see cref="RenderFrame"/>.
    /// </summary>
    public void RunFrame()
    {
        Audio.Clear();
        _debugFrameCompleted = false;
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

        CompleteFrame();
    }

    private void CompleteFrame()
    {
        UpdateInterrupts();
        _horizontalBlank.CompletePicture();
        Render();
        RenderFrame?.Invoke();
        Frames++;
        _nextFrame = unchecked(_nextFrame + FrameCycles);
    }

    /// <summary>
    /// Advance the RTC counter by whole seconds without running the CPU, as for
    /// time spent powered off; raised RTC flags can wake a sleeping system.
    /// </summary>
    /// <param name="seconds">Seconds to add to the counter.</param>
    public void AdvanceRtcSeconds(ulong seconds)
    {
        SynchronizePeripherals();
        if (Rtc.AdvanceSeconds(seconds, Sleeping))
        {
            Wake();
        }
        ScheduleNextEvent();
    }

    /// <inheritdoc/>
    public ushort Peek(uint address) => Bus.Peek(address);

    /// <summary>Render the current display contents into <see cref="Pixels"/> from the external LCD or the internal PPU.</summary>
    public void Render()
    {
        if (_lcd is not null)
        {
            _lcd.Render(PanelPixels, PanelWidth, PanelHeight);
        }
        else
        {
            FollowDisplayController();
            Render(_horizontalBlank.DrawnLines, PanelHeight);
        }
        if (_displayRotation != 0)
        {
            RotatePanel();
        }
    }

    /// <summary>
    /// Press or release an active-low input pin, latching key-change status
    /// and waking a sleeping system when that key wake-up is enabled.
    /// Out-of-range arguments are ignored.
    /// </summary>
    /// <param name="button">Button index, counted from <paramref name="firstBit"/>.</param>
    /// <param name="down">True to drive the pin low (pressed), false to release it high.</param>
    /// <param name="port">GPIO port index, 0-5 for ports A-F.</param>
    /// <param name="firstBit">Pin number of button 0 within the port.</param>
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
