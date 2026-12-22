// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

/// <summary>
/// Keeps what a recorded iteration compared, so a counter can be followed to
/// its limit. Few loops need it, and reading the operands of every compare
/// slows recording measurably, so a loop is first recorded without them and
/// once more with them if the analysis asks.
/// </summary>
internal abstract partial class LoopFastForward
{
    private const int CompareGroup = 4;
    private const int BasePointer = 5;

    // The compare instructions of the iteration whose operands are known, in order.
    private readonly List<LoopComparison> _comparisons = new();
    // The last loop whose analysis asked for them, and whether this recording keeps them.
    private uint _comparingLoop = uint.MaxValue;
    private bool _keepsComparisons;
    // Whether the iteration just analysed failed without the operands of a compare.
    private bool _missesComparison;

    /// <summary>
    /// Keep the operands of the compare instruction that just executed, which
    /// changed neither. Forms whose operands cannot be read back are left out:
    /// a counter they compare is then not followed.
    /// </summary>
    private void NoteComparison()
    {
        int left = (_nextOpcode >> 9) & 7;
        int mode = (_nextOpcode >> 6) & 7;
        int form = (_nextOpcode >> 3) & 7;
        int right = _nextOpcode & 7;
        ushort value;
        switch (mode, form)
        {
            case (0, _):
                // [bp+imm6]
                if (!TryReadOperand(out value))
                {
                    return;
                }
                break;
            case (1, _):
                value = (ushort)(_nextOpcode & 0x3f);
                break;
            case (3, _):
                // [r], possibly stepping the pointer, which must not be the compared register.
                if (left == right || !TryReadOperand(out value))
                {
                    return;
                }
                break;
            case (4, 0):
                if (right > BasePointer)
                {
                    return;
                }
                value = (ushort)_cpu.State.Registers[right];
                break;
            case (4, 1):
                left = right;
                value = Peek(_nextAddress + 1);
                break;
            case (4, 2):
                left = right;
                if (!TryReadOperand(out value))
                {
                    return;
                }
                break;
            default:
                return;
        }
        if (left <= BasePointer)
        {
            _comparisons.Add(new LoopComparison(_trace.Count, (ushort)_cpu.State.Registers[left], value));
        }
    }

    /// <summary>The word the last instruction read from RAM, if that was its only access.</summary>
    private bool TryReadOperand(out ushort value)
    {
        value = 0;
        if (_accesses.Count != _firstAccess + 1 || _accesses[_firstAccess].Write || IsRegister(_accesses[_firstAccess].Address))
        {
            return false;
        }
        value = _memory[_accesses[_firstAccess].Address];
        return true;
    }
}
