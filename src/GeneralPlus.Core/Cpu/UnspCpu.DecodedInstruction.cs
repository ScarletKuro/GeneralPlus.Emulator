// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    /// <summary>One instruction of a decoded block, with its timing resolved.</summary>
    /// <remarks>
    /// Fields run from widest to narrowest, so the instruction packs into 24
    /// bytes without padding between them.
    /// </remarks>
    private struct DecodedInstruction
    {
        /// <summary>
        /// Cycles including dependency stalls on earlier instructions of the
        /// block. The first two instructions depend on how the block is
        /// entered; for them this holds the base cycles only.
        /// </summary>
        public int Cycles;

        /// <summary>Hazards one instruction back that stall this one, including its data read.</summary>
        public uint PreviousStalls;

        /// <summary>Hazards two instructions back that stall this one.</summary>
        public uint OlderStalls;

        /// <summary>Hazards this instruction leaves, including its data write.</summary>
        public uint Hazards;

        /// <summary>The opcode, or for an extended instruction its extension word.</summary>
        public ushort Opcode;

        /// <summary>
        /// The second word of a two-word ALU instruction: its immediate or
        /// address. For a return, the low half of <see cref="Target"/>.
        /// </summary>
        public ushort Operand;

        /// <summary>Selects the handler body in UnspCpu.BlockDispatch.cs.</summary>
        public BlockInstructionKind Kind;

        /// <summary>Words from the instruction to the program counter its handler receives: 2 past an extension word.</summary>
        public byte HandlerOffset;

        /// <summary>A call, goto or return: it empties the pipeline.</summary>
        public bool Flushes;

        // The code-segment bits of Target; 0xff when no return was predicted.
        private byte _targetHigh;

        /// <summary>
        /// For a return the block followed, the address it predicts: the
        /// instruction after the matching call. NoTarget otherwise.
        /// </summary>
        public uint Target
        {
            readonly get => _targetHigh == 0xff ? NoTarget : ((uint)_targetHigh << 16) | Operand;
            set
            {
                _targetHigh = value == NoTarget ? (byte)0xff : (byte)(value >> 16);
                Operand = (ushort)value;
            }
        }
    }
}
