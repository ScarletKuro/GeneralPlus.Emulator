// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

// The time the ROM's routines take, measured by running a dump of it. Programs pace themselves
// by what is left of a frame, so their speed depends on it.
internal sealed partial class InternalServices
{
    private const uint SpiControl = 0x7940;
    // Commands and addresses included, a read of four words clocks 13 bytes and one of a page 260.
    private const int ReadFlashBytes = 13;
    private const int ReadPageBytes = 260;
    private const int ReadFlashCycles = 139;
    private const int LoadPageCycles = 3430;
    private const int OpenVoiceCycles = 770;
    private const int PlayVoiceCycles = 520;
    // Decoding a piece of a voice reads 46 bytes of the flash on average, a page at a time.
    private const int DecodePieceCycles = 10_500;
    private const int DecodePieceBytes = 46;
    private const int TimerInterruptCycles = 184;
    private const int FastInterruptCycles = 128;
    private const int VoiceSampleCycles = 100;
    // Stopping a channel turns its envelope down a step at a time.
    private const int EnvelopeStepCycles = 260;

    // Work that interrupts may interrupt is a loop in the ROM: r2 -= 1; jne; retf. Most of the ROM's
    // routines do not keep r2 either. The one that stops a channel keeps r1 to bp, and programs count
    // on it: its loop restores them before it returns.
    private const uint WorkLoop = 0xf200;
    private const int WorkLoopWords = 3;
    private const uint RestoringWorkLoop = 0xf210;
    private const int RestoringWorkLoopWords = 4;
    private const ushort SaveRegisters = 0xdaa8;
    private const ushort RestoreRegisters = 0x90a8;
    private const ushort DecrementR2 = 0x2441;
    private const ushort JumpBackNotZero = 0x4e42;
    private const ushort Goto = 0x9f0f;
    // A pass takes as long as a few of the ROM's instructions, so that there are not too many to
    // run; an interrupt waits for the end of one. The last two take only their own cycles: with
    // the call and the return that is the time of a routine that finds nothing to do.
    private const int WorkPassCycles = 100;
    private const int WorkPassOwnCycles = 5;
    private const int ShortPasses = 2;

    private int TransferCycles(int bytes) => 8 * bytes * (2 << (_machine.Peek(SpiControl) & 7));

    /// <summary>Lets the time pass before the next instruction, as a handler does that nothing interrupts.</summary>
    private void Charge(int cycles) => _machine.Cpu.PendingCycles += cycles;

    /// <summary>Sets the loop the routine ends with to take this long.</summary>
    private void WorkFor(int cycles)
    {
        _machine.Cpu.State.Registers[2] = (uint)Math.Min(ShortPasses + ((cycles + (WorkPassCycles / 2)) / WorkPassCycles), ushort.MaxValue);
    }

    private bool PassWorkLoop()
    {
        if (_machine.Cpu.State.Registers[2] <= ShortPasses)
        {
            return false;
        }
        Charge(WorkPassCycles - WorkPassOwnCycles);
        return true;
    }

    private void PlaceWorkLoops()
    {
        foreach (uint loop in (ReadOnlySpan<uint>)[WorkLoop, RestoringWorkLoop])
        {
            _machine.PlaceInternalRom(loop, DecrementR2);
            _machine.PlaceInternalRom(loop + 1, JumpBackNotZero);
        }
        _machine.PlaceInternalRom(WorkLoop + 2, ReturnInstruction);
        _machine.PlaceInternalRom(RestoringWorkLoop + 2, RestoreRegisters);
        _machine.PlaceInternalRom(RestoringWorkLoop + 3, ReturnInstruction);
    }
}
