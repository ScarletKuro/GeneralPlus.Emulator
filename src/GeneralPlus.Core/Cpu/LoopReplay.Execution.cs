// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>Repeating the iteration.</summary>
internal sealed partial class LoopReplay
{
    /// <summary>
    /// Repeats the iteration, starting where the recorded one ended, up to a
    /// limit or until a jump would go another way.
    /// </summary>
    /// <param name="limit">Most iterations to repeat.</param>
    /// <param name="start">CPU cycles, on the clock's scale, at which the first starts.</param>
    /// <param name="length">CPU cycles of an iteration.</param>
    /// <param name="clock">The clock it reads.</param>
    /// <returns>The iterations repeated; the slots hold what the last one left.</returns>
    public long Run(long limit, long start, long length, ILoopClock clock)
    {
        ReadOnlySpan<LoopClockRead> reads = CollectionsMarshal.AsSpan(_clockReads);
        long lastRead = reads[^1].Offset;
        ulong count = clock.CountAfter(start);
        long nextCount = clock.CyclesUntil(count + 1);
        long done = 0;
        while (done < limit)
        {
            for (int read = 0; read < reads.Length; read++)
            {
                long time = start + reads[read].Offset;
                while (time >= nextCount)
                {
                    count++;
                    nextCount = clock.CyclesUntil(count + 1);
                }
                _counts[read] = count;
            }
            Array.Copy(_values, _before, _slotCount);
            if (!Execute())
            {
                Array.Copy(_before, _values, _slotCount);
                return done;
            }
            done++;
            start += length;
            if (_counts[0] == count && start + lastRead < nextCount && LeftNothingChanged())
            {
                // The next iterations read the same count from the same state,
                // so they repeat this one, until one reads after the count changes.
                long same = Math.Min(((nextCount - 1 - start - lastRead) / length) + 1, limit - done);
                done += same;
                start += same * length;
            }
        }
        return done;
    }

    private bool LeftNothingChanged()
    {
        for (int slot = 0; slot < _slotCount; slot++)
        {
            if (_variesAtStart[slot] && _values[slot] != _before[slot])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Executes the operations once; false if a jump goes another way than recorded.</summary>
    private bool Execute()
    {
        ushort[] values = _values;
        foreach (ref readonly Operation operation in CollectionsMarshal.AsSpan(_operations))
        {
            ushort left = operation.Left >= 0 ? values[operation.Left] : operation.LeftValue;
            ushort right = operation.Right >= 0 ? values[operation.Right] : operation.RightValue;
            switch (operation.Kind)
            {
                case OperationKind.Set:
                    values[operation.Destination] = right;
                    break;
                case OperationKind.Merge:
                    values[operation.Destination] = (ushort)((left & operation.Mask) | (right & ~operation.Mask));
                    break;
                case OperationKind.Arithmetic:
                    ushort result = Compute(operation.Code, left, right, values[Flags], operation.Mask, out ushort flags);
                    values[Flags] = flags;
                    if (operation.Destination >= 0)
                    {
                        values[operation.Destination] = result;
                    }
                    break;
                case OperationKind.Shift:
                    values[operation.Destination] = Shift(operation.Code, left, ref values[ShiftBuffer]);
                    break;
                case OperationKind.Clock:
                    values[operation.Destination] = (byte)(_counts[operation.Code] >> _clockReads[operation.Code].Shift);
                    break;
                default:
                    if (UnspCpu.JumpTaken(operation.Code, values[Flags] >> CarryBit) != (operation.RightValue != 0))
                    {
                        return false;
                    }
                    break;
            }
        }
        return true;
    }

    // The arithmetic flags are SR bits 9-6; carry is the lowest.
    private const int CarryBit = 6;

    /// <summary>An ALU operation as the CPU performs it, replacing the flags of the mask.</summary>
    private static ushort Compute(int operation, ushort left, ushort right, ushort oldFlags, ushort mask, out ushort flags)
    {
        uint carryIn = (oldFlags & UnspCpu.Carry) != 0 ? 1u : 0u;
        ushort addend = operation is 2 or 3 or 4 ? (ushort)~right : right;
        uint result = operation switch
        {
            0 => (uint)(left + addend),
            1 or 3 => (uint)(left + addend) + carryIn,
            2 or 4 => (uint)(left + addend) + 1,
            6 => (uint)-right,
            8 => (uint)(left ^ right),
            10 => (uint)(left | right),
            11 or 12 => (uint)(left & right),
            // Load and store.
            9 => right,
            _ => left
        };
        uint set = (ushort)result == 0 ? UnspCpu.Zero : 0;
        if ((result & 0x8000) != 0)
        {
            set |= UnspCpu.Negative;
        }
        if (operation <= 4)
        {
            bool carry = (result & 0x10000) != 0;
            if (carry)
            {
                set |= UnspCpu.Carry;
            }
            if (carry != (((left ^ addend) & 0x8000) != 0))
            {
                set |= UnspCpu.Sign;
            }
        }
        flags = (ushort)((oldFlags & (uint)~mask) | (set & mask));
        return (ushort)result;
    }

    /// <summary>A shifted operand as the CPU forms it. The form is the opcode's mode and count fields, bits 8-3.</summary>
    private static ushort Shift(int form, ushort value, ref ushort buffer)
    {
        int mode = form >> 3;
        int count = form & 7;
        uint shifted;
        if (mode == 4)
        {
            // Arithmetic shift right.
            shifted = ((uint)value << 4) | buffer;
            if ((shifted & 0x80000) != 0)
            {
                shifted |= 0xf00000;
            }
            shifted >>= count - 3;
            buffer = (ushort)(shifted & 15);
            return (ushort)(shifted >> 4);
        }
        if (mode == 5)
        {
            if ((count & 4) != 0)
            {
                shifted = (((uint)value << 4) | buffer) >> (count - 3);
                buffer = (ushort)(shifted & 15);
                return (ushort)(shifted >> 4);
            }
            shifted = (((uint)buffer << 16) | value) << (count + 1);
            buffer = (ushort)((shifted >> 16) & 15);
            return (ushort)shifted;
        }
        // Rotate through the shift buffer.
        shifted = ((((uint)buffer << 16) | value) << 4) | buffer;
        if ((count & 4) != 0)
        {
            shifted >>= count - 3;
            buffer = (ushort)(shifted & 15);
        }
        else
        {
            shifted <<= count + 1;
            buffer = (ushort)((shifted >> 20) & 15);
        }
        return (ushort)(shifted >> 4);
    }
}
