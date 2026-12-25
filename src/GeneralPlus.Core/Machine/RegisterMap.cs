// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Machine;

/// <summary>
/// The hardware register space 0x7000-0x7fff: for each address, how reads
/// and writes behave and how they relate to machine time.
/// </summary>
/// <remarks>
/// <para>
/// Every register holds its last written word in bus memory. A register
/// without a reader returns that word; a register without a writer only
/// stores it. Peripherals declare their registers and attach handlers, so
/// one register access is one table lookup and at most one handler call.
/// </para>
/// <para>
/// The chips declare the whole space, so a register the model does not know
/// reads as memory without any report; the debugger lists such reads. Palette
/// and sprite RAM (0x7300-0x77ff) are memory windows handled by the bus, not
/// registers.
/// </para>
/// </remarks>
public sealed partial class RegisterMap
{
    /// <summary>Lowest word address of the register space.</summary>
    public const uint First = 0x7000;

    /// <summary>Highest word address of the register space.</summary>
    public const uint Last = 0x7fff;

    private readonly Entry[] _entries = new Entry[Last - First + 1];

    /// <summary>Declare registers with their timing; any handlers attached earlier are kept.</summary>
    public void Declare(uint first, uint last, RegisterTiming timing)
    {
        foreach (uint address in Range(first, last))
        {
            ref Entry entry = ref _entries[address - First];
            entry.Declared = true;
            entry.Timing = timing;
        }
    }

    /// <summary>Attach a reader to declared registers.</summary>
    public void MapRead(uint first, uint last, RegisterReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        foreach (uint address in Range(first, last))
        {
            DeclaredEntry(address).Reader = reader;
        }
    }

    /// <summary>Attach a writer to declared registers.</summary>
    public void MapWrite(uint first, uint last, RegisterWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (uint address in Range(first, last))
        {
            // Replaces a queued writer too: one effect for interpreted and compiled writes.
            ref Entry entry = ref DeclaredEntry(address);
            entry.Writer = writer;
            entry.QueuedWriter = null;
            entry.QueuedCapture = 0;
        }
    }

    /// <summary>
    /// Attach a writer whose effect may run after compiled code returns: it
    /// must depend only on its old and new value and the word of
    /// <paramref name="capture"/>, and change nothing the CPU can read
    /// (docs/RECOMPILER.md). The interpreter still runs it at once.
    /// </summary>
    /// <param name="address">Register word address.</param>
    /// <param name="capture">Register whose word the effect reads, captured when the word is written.</param>
    /// <param name="writer">Handler run, after the written words are stored, for consecutive writes to the register.</param>
    public void MapQueuedWrite(uint address, uint capture, QueuedRegisterWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ref Entry entry = ref DeclaredEntry(address);
        entry.Writer = null;
        entry.QueuedWriter = writer;
        entry.QueuedCapture = capture;
    }

    /// <summary>Attach a reader to one declared register.</summary>
    /// <param name="address">Register word address.</param>
    /// <param name="reader">Handler that returns the value firmware reads.</param>
    public void MapRead(uint address, RegisterReader reader)
    {
        MapRead(address, address, reader);
    }

    /// <summary>Attach a writer to one declared register.</summary>
    /// <param name="address">Register word address.</param>
    /// <param name="writer">Handler run after the written word is stored.</param>
    public void MapWrite(uint address, RegisterWriter writer)
    {
        MapWrite(address, address, writer);
    }

    /// <summary>Whether an address lies in the register space and has been declared; never throws.</summary>
    /// <param name="address">Word address to test.</param>
    public bool IsDeclared(uint address)
    {
        return address - First < (uint)_entries.Length && _entries[address - First].Declared;
    }

    /// <summary>Whether reading or writing a declared register does more than access its stored word.</summary>
    /// <param name="address">Register word address.</param>
    /// <exception cref="ArgumentOutOfRangeException">The register is not declared.</exception>
    public bool HasHandler(uint address)
    {
        ref Entry entry = ref DeclaredEntry(address);
        return entry.Reader is not null || entry.Writer is not null || entry.QueuedWriter is not null;
    }

    /// <summary>The timing a declared register was declared with.</summary>
    /// <param name="address">Register word address.</param>
    /// <exception cref="ArgumentOutOfRangeException">The register is not declared.</exception>
    public RegisterTiming TimingOf(uint address)
    {
        return DeclaredEntry(address).Timing;
    }

    /// <summary>The register's writer, or null when writes only store or are queued; lets a caller wrap it.</summary>
    public RegisterWriter? WriterOf(uint address)
    {
        return DeclaredEntry(address).Writer;
    }

    /// <summary>The entry for a register address; the bus checks <see cref="Entry.Declared"/>.</summary>
    internal ref readonly Entry this[uint address] => ref _entries[address - First];

    private ref Entry DeclaredEntry(uint address)
    {
        if (!IsDeclared(address))
        {
            throw new ArgumentOutOfRangeException(nameof(address), $"Register {address:x4} is not declared.");
        }
        return ref _entries[address - First];
    }

    private static IEnumerable<uint> Range(uint first, uint last)
    {
        if (first < First || last > Last || first > last)
        {
            throw new ArgumentOutOfRangeException(nameof(first), $"Register range {first:x4}-{last:x4} is outside {First:x4}-{Last:x4}.");
        }
        for (uint address = first; address <= last; address++)
        {
            yield return address;
        }
    }
}
