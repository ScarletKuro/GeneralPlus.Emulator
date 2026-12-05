// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using System.Text.Json;

namespace GeneralPlus.Diagnostics.Traces;

public sealed record FrameSnapshot(FrameFingerprint Fingerprint, byte[] State, ushort[] Memory, ushort[] Palette,
    ushort[] Sprites, uint[] Pixels, int Width, int Height, short[] Audio, uint[] Registers, JsonElement Cpu, HardwareEvent[] RecentEvents)
{
    public static FrameSnapshot Capture(Gpl951xx machine, int frame, HardwareHistory? history = null)
    {
        byte[] state = machine.CreateDiagnosticState();
        return new(FrameFingerprint.Capture(machine, frame, state), state, (ushort[])machine.Bus.Memory.Clone(),
            (ushort[])machine.Bus.Palette.Clone(), (ushort[])machine.Bus.Sprites.Clone(), (uint[])machine.Pixels.Clone(),
            machine.PixelWidth, machine.PixelHeight, machine.Audio.ToArray(), (uint[])machine.Cpu.State.Registers.Clone(),
            JsonSerializer.SerializeToElement(machine.Cpu.State, DiagnosticJsonContext.Default.CpuState), history?.Events ?? []);
    }
}
