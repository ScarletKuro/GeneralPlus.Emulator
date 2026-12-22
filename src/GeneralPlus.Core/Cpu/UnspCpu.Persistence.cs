// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Cpu;

// The CPU's part of a checkpoint, in the pieces and order the released GPL951xx layout has.
public sealed partial class UnspCpu
{
    /// <summary>Registers, flags, interrupt levels and DIVQ progress.</summary>
    internal void ArchiveRegisters(SessionArchive archive)
    {
        ref CpuState state = ref State;
        archive.Values(state.Registers);
        archive.Values(state.SecondaryBank);
        state.EnableIrq = archive.U32(state.EnableIrq);
        state.EnableFiq = archive.U32(state.EnableFiq);
        state.FirMove = archive.U32(state.FirMove);
        state.Fiq = archive.U32(state.Fiq);
        state.Irq = archive.U32(state.Irq);
        state.PendingInterrupts = archive.U32(state.PendingInterrupts);
        state.ShiftBuffer = archive.U32(state.ShiftBuffer);
        state.Aq = archive.U32(state.Aq);
        state.Fraction = archive.U32(state.Fraction);
        state.Bank = archive.U32(state.Bank);
        state.NestedInterrupts = archive.U32(state.NestedInterrupts);
        state.Priority = archive.U32(state.Priority);
        state.DivisionBit = archive.U32(state.DivisionBit);
        state.DivisionDividend = archive.U32(state.DivisionDividend);
        state.DivisionDivisor = archive.U32(state.DivisionDivisor);
        state.DivisionAccumulator = archive.U32(state.DivisionAccumulator);
    }

    /// <summary>The shift buffers of interrupted code.</summary>
    internal void ArchiveInterruptShiftBuffers(SessionArchive archive)
    {
        ref CpuState state = ref State;
        state.IrqShiftBuffer = archive.U32(state.IrqShiftBuffer);
        state.FiqShiftBuffer = archive.U32(state.FiqShiftBuffer);
    }

    /// <summary>
    /// Checkpoints store the register and effect parts of each pipeline
    /// hazard word separately: registers, older registers, effects, older effects.
    /// </summary>
    internal void ArchivePipeline(SessionArchive archive)
    {
        ref CpuState state = ref State;
        uint registers = archive.U32(state.PipelineHazards & PipelineHazards.Registers);
        uint olderRegisters = archive.U32(state.PipelineOlderHazards & PipelineHazards.Registers);
        uint effects = archive.U32(state.PipelineHazards >> PipelineHazards.EffectShift);
        uint olderEffects = archive.U32(state.PipelineOlderHazards >> PipelineHazards.EffectShift);
        state.PipelineHazards = CombineHazards(registers, effects);
        state.PipelineOlderHazards = CombineHazards(olderRegisters, olderEffects);
    }

    /// <summary>Whether a restored pipeline history is one the CPU can reach.</summary>
    internal bool ValidPipeline => (State.PipelineHazards | State.PipelineOlderHazards) <= PipelineHazards.All;

    /// <summary>Out-of-range parts give a word above <see cref="PipelineHazards.All"/>, which restore rejects.</summary>
    private static uint CombineHazards(uint registers, uint effects)
    {
        if (registers > PipelineHazards.Registers || effects > PipelineHazards.All >> PipelineHazards.EffectShift)
        {
            return uint.MaxValue;
        }
        return registers | (effects << PipelineHazards.EffectShift);
    }
}
