// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class RegisterMap
{
    /// <summary>One register: whether it exists, its timing and its handlers.</summary>
    internal struct Entry
    {
        public RegisterReader? Reader;
        public RegisterWriter? Writer;
        public RegisterTiming Timing;
        public bool Declared;
    }
}
