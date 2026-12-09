// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu.Compilation;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class QueuedWriteLayoutTests
{
    [Fact]
    public void QueuedWriteMatchesTheQueueEntriesCompiledCodeWrites()
    {
        // Compiled code stores address, old value, value and captured word as
        // consecutive 16-bit words; the bus reads the queue in place.
        Assert.Equal(CompiledContext.QueueEntrySize, Unsafe.SizeOf<QueuedWrite>());
        Assert.Equal(0, (int)Marshal.OffsetOf<QueuedWrite>(nameof(QueuedWrite.Address)));
        Assert.Equal(2, (int)Marshal.OffsetOf<QueuedWrite>(nameof(QueuedWrite.Old)));
        Assert.Equal(4, (int)Marshal.OffsetOf<QueuedWrite>(nameof(QueuedWrite.Value)));
        Assert.Equal(6, (int)Marshal.OffsetOf<QueuedWrite>(nameof(QueuedWrite.Captured)));
    }
}
