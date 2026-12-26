// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>A machine of input pins alone, whose sample ticks the test drives.</summary>
internal sealed class PinsMachine : ITimedInputMachine
{
    public ushort[] Buttons { get; } = new ushort[6];

    public ushort[] Pins { get; } = new ushort[6];

    public ushort ReadPins(int port) => Pins[port];

    public ulong CyclesPerSecond => 96_000_000;

    public Action<ulong>? SampleInputs { get; set; }

    public ulong InputsRestUntil { get; set; }

    public ulong Frames => 0;

    public UnspCpu Cpu => throw new NotSupportedException();

    public ulong Cycles => 0;

    public ulong Instructions => 0;

    public bool Sleeping => false;

    public bool Waiting => false;

    public int PixelWidth => 0;

    public int PixelHeight => 0;

    public uint[] Pixels => [];

    public ulong SkippedLoopInstructions => 0;

    public LoopRecordingStatistics LoopRecordings => default;

    public List<short> Audio { get; } = [];

    public void SetButton(int button, bool down, int port, int firstBit)
    {
        ushort mask = (ushort)(1 << (firstBit + button));
        Buttons[port] = (ushort)(down ? Buttons[port] & ~mask : Buttons[port] | mask);
    }

    public void RunFrame() => throw new NotSupportedException();

    public void Reset() => throw new NotSupportedException();

    public void StepInstruction() => throw new NotSupportedException();

    public void Render() => throw new NotSupportedException();

    public ushort Peek(uint address) => throw new NotSupportedException();

    public ulong BoardIdentity { get; set; }

    public byte[] CreateCheckpoint() => throw new NotSupportedException();

    public bool TryRestoreCheckpoint(ReadOnlySpan<byte> file, [NotNullWhen(false)] out string? error)
        => throw new NotSupportedException();

    public byte[] CreateDiagnosticState() => throw new NotSupportedException();
}
