// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private readonly InternalServices? _services;

    // The ROM itself, when it runs in the place of the services.
    private ushort[]? _internalRomDump;

    /// <summary>
    /// Restarts with a dump of the internal ROM in the place of the model's services, to check them
    /// against it. Its checkpoints restore only into a machine with the same dump.
    /// </summary>
    /// <param name="words">The ROM from word F000h to FFFFh.</param>
    /// <exception cref="InvalidOperationException">The board does not use the services.</exception>
    /// <exception cref="ArgumentException">The dump has another size.</exception>
    public void RunInternalRom(ReadOnlySpan<ushort> words)
    {
        if (_services is null)
        {
            throw new InvalidOperationException("Only a board that uses the internal ROM's services can run the ROM.");
        }
        if (words.Length != InternalServices.LastVector - InternalServices.RomStart + 1)
        {
            throw new ArgumentException("The internal ROM has 4096 words.", nameof(words));
        }
        if (_internalRomDump is not null)
        {
            throw new InvalidOperationException("The machine already runs a dump of the internal ROM.");
        }
        _internalRomDump = words.ToArray();
        _romIdentity ^= PersistenceHash.Compute(MemoryMarshal.AsBytes(words));
        Cpu.TrapEmptyBootRegion = false;
        Reset();
    }

    /// <summary>Runs a frame one instruction at a time: only then is the program counter exact when a dump's transfers are charged.</summary>
    private void StepFrame()
    {
        ulong start = Frames;
        do
        {
            StepInstruction();
        }
        while (Frames == start);
    }

    /// <summary>
    /// Lets a dump's own flash reads take the time the services charge for them: it waits for every
    /// byte, and the SPI controller's transfers take none.
    /// </summary>
    private void ChargeInternalRomTransfer()
    {
        if (_internalRomDump is not null && Cpu.ProgramCounter >= InternalServices.RomStart && Cpu.ProgramCounter <= InternalServices.LastVector)
        {
            Cpu.PendingCycles += 8 * (2 << (_memory[SpiControl] & 7));
        }
    }

    /// <summary>Puts a word where the CPU sees the internal ROM, which it cannot write.</summary>
    internal void PlaceInternalRom(uint address, ushort word) => _memory[address] = word;
}
