// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection.Emit;

namespace GeneralPlus.Compilation.IL;

internal sealed partial class ILCode
{
    /// <summary>An open block, loop or if and the labels branches to it use.</summary>
    private sealed class Frame(FrameKind kind, Label target, Label elseLabel)
    {
        public FrameKind Kind { get; } = kind;

        /// <summary>Where a branch to the frame goes: a loop's start, otherwise its end.</summary>
        public Label Target { get; } = target;

        /// <summary>An if's else branch; marked at its end when it has none.</summary>
        public Label Else { get; } = elseLabel;

        public bool HasElse { get; set; }
    }

    private enum FrameKind
    {
        Block,
        Loop,
        If,
    }
}
