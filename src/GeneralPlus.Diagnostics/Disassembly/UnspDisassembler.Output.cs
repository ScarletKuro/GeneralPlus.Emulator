// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;

namespace GeneralPlus.Diagnostics.Disassembly;

public static partial class UnspDisassembler
{
    /// <summary>The text of the instruction being decoded, and the fixed address it transfers control to.</summary>
    private sealed class Output
    {
        private readonly StringBuilder _text = new();

        /// <summary>Target of a relative jump, call or far jump; null for other instructions and register-indirect transfers.</summary>
        public uint? Target { get; set; }

        public void Append(string text)
        {
            _text.Append(text);
        }

        public override string ToString()
        {
            return _text.ToString();
        }
    }
}
