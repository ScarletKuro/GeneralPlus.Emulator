// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Repeats a recorded loop iteration that waits for a hardware clock, by
/// computing only what depends on the clock.
/// </summary>
/// <remarks>
/// <para>
/// Such an iteration is not a fixed point: it reads another count each time and
/// leaves it in registers, stack frames and variables. But few of its instructions
/// handle the count; all others do the same in every iteration. This class finds
/// the former, once per recording, and then executes only those for each iteration
/// with the count the clock will show at that moment.
/// </para>
/// <para>
/// Values live in slots: a register, the arithmetic flags, the shift buffer or
/// a RAM word. A slot varies if it depends on the clock or on another varying slot, or
/// if the recorded iteration left it changed. Analysis follows the recorded
/// instructions, emitting an <see cref="Operation"/> for each that reads a varying
/// slot, and repeats with the slots that vary at the end varying from the start until there are no more.
/// Everything else holds the same value at the same instruction of every iteration,
/// so the recorded values serve as constants.
/// </para>
/// <para>
/// The analysis fails if a varying value would form an address, the program counter or
/// a segment, reach a hardware register, or be read by an instruction not modelled here.
/// A jump that depends on a varying flag must go the way it was recorded: the first
/// iteration in which it does not is left for the CPU to execute, from exactly
/// the state the iterations before it leave. All iterations repeated so take the same
/// path, and so the same number of cycles.
/// </para>
/// <para>
/// As a check of the analysis itself, the recorded iteration is replayed first
/// and must leave the values the CPU left.
/// </para>
/// </remarks>
internal sealed partial class LoopReplay
{
    private const int StackPointer = 0;
    private const int BasePointer = 5;
    private const int StatusRegister = 6;
    private const int ProgramCounter = 7;
    private const ushort ArithmeticFlags = (ushort)(UnspCpu.Negative | UnspCpu.Zero | UnspCpu.Sign | UnspCpu.Carry);
    private const ushort LogicFlags = (ushort)(UnspCpu.Negative | UnspCpu.Zero);

    // Slots 0-5 are the registers SP to BP and 6 the arithmetic flags of SR.
    private const int Flags = StatusRegister;
    private const int ShiftBuffer = 7;
    // The shifted operand of the instruction being executed.
    private const int Shifted = 8;
    private const int FirstWord = 9;
    private const int SlotLimit = 64;
    private const int None = -1;
    // Each pass finds at least one more varying slot; real loops need two or three.
    private const int PassLimit = 8;
    private const int ClockReadLimit = 8;

    private readonly uint _ramEnd;
    private readonly LoopAddressMap<int> _wordSlots;
    private readonly uint[] _addresses = new uint[SlotLimit];
    private readonly bool[] _variesAtStart = new bool[SlotLimit];
    private readonly bool[] _varies = new bool[SlotLimit];
    // Whether a word holds SR as a call pushed it: only its arithmetic flags vary.
    private readonly bool[] _pushedStatus = new bool[SlotLimit];
    private readonly ushort[] _values = new ushort[SlotLimit];
    private readonly ushort[] _before = new ushort[SlotLimit];
    private readonly List<Operation> _operations = new();
    private readonly List<LoopClockRead> _clockReads = new();
    private readonly ulong[] _counts = new ulong[ClockReadLimit];
    private int _slotCount;

    /// <summary>Creates the analysis for a chip's memory layout.</summary>
    /// <param name="ramEnd">One past the last internal RAM word, where hardware registers begin.</param>
    /// <param name="dataEnd">One past the highest data address an iteration can access.</param>
    public LoopReplay(uint ramEnd, uint dataEnd)
    {
        _ramEnd = ramEnd;
        _wordSlots = new(dataEnd);
    }

    /// <summary>Lists the words that differ between iterations, as the last iteration repeated leaves them.</summary>
    public void GetWords(List<(uint Address, ushort Value)> words)
    {
        words.Clear();
        for (int slot = FirstWord; slot < _slotCount; slot++)
        {
            if (_variesAtStart[slot])
            {
                words.Add((_addresses[slot], _values[slot]));
            }
        }
    }

    /// <summary>Stores the registers and flags the last iteration repeated leaves.</summary>
    public void StoreRegisters(ref CpuRegisters registers, ref uint shiftBuffer)
    {
        for (int register = 0; register < StatusRegister; register++)
        {
            if (_variesAtStart[register])
            {
                registers[register] = _values[register];
            }
        }
        if (_variesAtStart[Flags])
        {
            registers[StatusRegister] = (registers[StatusRegister] & ~(uint)ArithmeticFlags) | _values[Flags];
        }
        if (_variesAtStart[ShiftBuffer])
        {
            shiftBuffer = _values[ShiftBuffer];
        }
    }

    /// <summary>Finds what varies in a recorded iteration and how; false if it cannot be repeated this way.</summary>
    /// <param name="instructions">The executed instructions, in order.</param>
    /// <param name="snapshots">The machine before each of them, then after the last.</param>
    /// <param name="accesses">Their data accesses.</param>
    /// <param name="changed">Every word the iteration left changed, with its value before.</param>
    /// <param name="clockReads">Its clock reads, in order.</param>
    /// <param name="recordedCounts">The clock's count at each of them.</param>
    /// <param name="startOf">Reads a word as it was before the iteration.</param>
    /// <param name="endOf">Reads a word as it is after the iteration.</param>
    /// <param name="operands">Reads the word after an instruction (its immediate).</param>
    public bool Prepare(ReadOnlySpan<LoopInstruction> instructions, ReadOnlySpan<LoopSnapshot> snapshots,
        ReadOnlySpan<LoopAccess> accesses, ReadOnlySpan<(uint Address, ushort Start)> changed,
        ReadOnlySpan<LoopClockRead> clockReads, ReadOnlySpan<ulong> recordedCounts,
        Func<uint, ushort> startOf, Func<uint, ushort> endOf, Func<uint, ushort> operands)
    {
        if (clockReads.Length > ClockReadLimit || LoopValueFlow.MayChangeOwnCode(instructions, accesses))
        {
            return false;
        }
        _clockReads.Clear();
        _clockReads.AddRange(clockReads);
        _operands = operands;
        _wordSlots.Clear();
        _slotCount = FirstWord;
        Array.Clear(_variesAtStart);
        ref readonly LoopSnapshot start = ref snapshots[0];
        ref readonly LoopSnapshot end = ref snapshots[^1];
        for (int register = 0; register < StatusRegister; register++)
        {
            _variesAtStart[register] = start.Registers[register] != end.Registers[register];
        }
        _variesAtStart[Flags] = ((start.Registers[StatusRegister] ^ end.Registers[StatusRegister]) & ArithmeticFlags) != 0;
        _variesAtStart[ShiftBuffer] = start.ShiftBuffer != end.ShiftBuffer;
        foreach ((uint address, _) in changed)
        {
            if (!IsRam(address) && !IsClockData(address))
            {
                return false;
            }
            int slot = SlotOf(address);
            if (slot == None)
            {
                return false;
            }
            _variesAtStart[slot] = true;
        }
        for (int pass = 0; ; pass++)
        {
            if (pass == PassLimit || !Follow(instructions, snapshots, accesses))
            {
                return false;
            }
            if (!VariesMoreAtEnd())
            {
                break;
            }
        }
        for (int slot = 0; slot < _slotCount; slot++)
        {
            if (_variesAtStart[slot] && !_varies[slot])
            {
                Emit(OperationKind.Set, 0, slot, None, 0, None, ValueIn(in end, slot, endOf), 0);
            }
        }
        return ReproducesRecording(in start, in end, recordedCounts, startOf, endOf);
    }

    /// <summary>Replays the recorded iteration and compares the result with the CPU's; leaves the slots as after it.</summary>
    private bool ReproducesRecording(in LoopSnapshot start, in LoopSnapshot end, ReadOnlySpan<ulong> counts,
        Func<uint, ushort> startOf, Func<uint, ushort> endOf)
    {
        for (int slot = 0; slot < _slotCount; slot++)
        {
            _values[slot] = ValueIn(in start, slot, startOf);
        }
        counts.CopyTo(_counts);
        if (!Execute())
        {
            return false;
        }
        for (int slot = 0; slot < _slotCount; slot++)
        {
            ushort value = ValueIn(in end, slot, endOf);
            if (_variesAtStart[slot] && _values[slot] != value)
            {
                return false;
            }
            _values[slot] = value;
        }
        return true;
    }

    /// <summary>Whether slots vary at the end that did not at the start; they then do from now on.</summary>
    private bool VariesMoreAtEnd()
    {
        bool more = false;
        for (int slot = 0; slot < _slotCount; slot++)
        {
            if (slot != Shifted && _varies[slot] && !_variesAtStart[slot])
            {
                _variesAtStart[slot] = true;
                more = true;
            }
        }
        return more;
    }

    private ushort ValueIn(in LoopSnapshot snapshot, int slot, Func<uint, ushort> wordAt)
    {
        return slot switch
        {
            < Flags => (ushort)snapshot.Registers[slot],
            Flags => (ushort)(snapshot.Registers[StatusRegister] & ArithmeticFlags),
            ShiftBuffer => (ushort)snapshot.ShiftBuffer,
            Shifted => 0,
            _ => wordAt(_addresses[slot])
        };
    }

    private bool IsRam(uint address) => address < _ramEnd;

    private bool IsClockData(uint address)
    {
        foreach (LoopClockRead read in CollectionsMarshal.AsSpan(_clockReads))
        {
            if (read.Data == address)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The slot of a word, given one if it has none; <see cref="None"/> when there are too many.</summary>
    private int SlotOf(uint address)
    {
        if (_wordSlots.TryGetValue(address, out int slot))
        {
            return slot;
        }
        if (_slotCount == SlotLimit)
        {
            return None;
        }
        slot = _slotCount++;
        _addresses[slot] = address;
        _variesAtStart[slot] = false;
        _varies[slot] = false;
        _pushedStatus[slot] = false;
        _wordSlots.Set(address, slot);
        return slot;
    }

    private void Emit(OperationKind kind, int code, int destination, int left, ushort leftValue, int right, ushort rightValue, ushort mask)
    {
        _operations.Add(new Operation(kind, code, destination, left, leftValue, right, rightValue, mask));
    }
}
