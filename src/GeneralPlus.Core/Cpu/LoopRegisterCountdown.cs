// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>A recorded delay loop iteration that only counts a register down.</summary>
/// <param name="Register">The register it counts in.</param>
/// <param name="Step">What each iteration adds to it, modulo 65536.</param>
/// <param name="IterationLimit">How many iterations after the recorded one set the same flags, and so repeat it.</param>
/// <remarks>
/// The iteration may hold only NOPs, relative jumps and one subtraction of a
/// constant from the register, which replaces every arithmetic flag. No jump
/// before it may read a flag, as after a skip the flags are those of an earlier
/// iteration. Every jump then goes the same way while the subtraction sets the
/// same flags, and nothing else can see the register.
/// </remarks>
internal readonly record struct LoopRegisterCountdown(int Register, ushort Step, long IterationLimit)
{
    /// <summary>Recognises such an iteration.</summary>
    /// <param name="instructions">The executed instructions, in order. They must have made no data access.</param>
    /// <param name="start">The registers before the iteration.</param>
    /// <param name="countdown">The register's change in every iteration.</param>
    public static bool TryFind(ReadOnlySpan<LoopInstruction> instructions, in CpuRegisters start, out LoopRegisterCountdown countdown)
    {
        countdown = default;
        bool found = false;
        foreach (LoopInstruction instruction in instructions)
        {
            ushort op = instruction.Opcode;
            if ((op & 0xf1e7) == 0xf165)
            {
                // NOP
                continue;
            }
            int group = op >> 12;
            if (group < 15 && (op & 0x0f80) == 0x0e00)
            {
                // A relative jump.
                if (!found && UnspCpu.JumpConditionFlags(group) != 0)
                {
                    return false;
                }
                continue;
            }
            int register = (op >> 9) & 7;
            ushort constant = (ushort)(op & 0x3f);
            // r -= imm6, for R1-R4 and BP.
            if (found || (op & 0xf1c0) != 0x2040 || register is 0 or > 5 || constant == 0)
            {
                return false;
            }
            // A subtraction sets the flags a compare of the same operands does.
            var step = (ushort)-constant;
            long limit = new LoopComparison(0, (ushort)start[register], constant).IterationsWithSameFlags(leftMoves: true, step);
            countdown = new LoopRegisterCountdown(register, step, limit);
            found = true;
        }
        return found;
    }
}
