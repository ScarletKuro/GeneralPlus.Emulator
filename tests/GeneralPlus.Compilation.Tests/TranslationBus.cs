// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Compilation.Tests;

/// <summary>A bus that notes when a block using a register is translated for it, holding the translation until opened.</summary>
internal sealed class TranslationBus(bool open) : CpuBus, IDisposable
{
    private readonly ManualResetEventSlim _open = new(open);
    private volatile bool _translated;

    public bool Translated => _translated;

    public void Open()
    {
        _open.Set();
    }

    public override CompiledRegisterAccess CompiledAccess(uint address)
    {
        _translated = true;
        _open.Wait();
        return CompiledRegisterAccess.None;
    }

    public override ushort Read(uint address) => throw new NotSupportedException();

    public override void Write(uint address, ushort value) => throw new NotSupportedException();

    public void Dispose()
    {
        _open.Dispose();
    }
}
