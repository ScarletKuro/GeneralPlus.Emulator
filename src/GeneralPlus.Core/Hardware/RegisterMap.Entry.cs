// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class RegisterMap
{
    /// <summary>One register: whether it exists, its timing and its handlers.</summary>
    internal struct Entry
    {
        public RegisterReader? Reader;
        public RegisterWriter? Writer;
        /// <summary>For a queued write, in place of <see cref="Writer"/>: its effect.</summary>
        public QueuedRegisterWriter? QueuedWriter;
        /// <summary>For a queued write: the register its effect captures; 0 for an ordinary writer.</summary>
        public uint QueuedCapture;
        public RegisterTiming Timing;
        public bool Declared;
    }
}
