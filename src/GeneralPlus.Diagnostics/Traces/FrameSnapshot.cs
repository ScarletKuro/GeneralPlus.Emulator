// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Everything a frame archive keeps of the machine after a frame, for verification and divergence reports.</summary>
/// <param name="Fingerprint">The frame's fingerprint.</param>
/// <param name="State">The full diagnostic machine state.</param>
/// <param name="Memory">The chip's internal RAM and register words; external memory is hashed in the state.</param>
/// <param name="Palette">Palette RAM.</param>
/// <param name="Sprites">Sprite RAM.</param>
/// <param name="Pixels">The ARGB frame buffer.</param>
/// <param name="Width">Frame buffer width in pixels.</param>
/// <param name="Height">Frame buffer height in pixels.</param>
/// <param name="Audio">The frame's PCM samples.</param>
/// <param name="Registers">CPU registers SP, R1–R4, BP, SR and PC.</param>
/// <param name="Cpu">The complete CPU state as JSON.</param>
/// <param name="RecentEvents">Recent hardware accesses, when a history was recording.</param>
public sealed record FrameSnapshot(FrameFingerprint Fingerprint, byte[] State, ushort[] Memory, ushort[] Palette,
    ushort[] Sprites, uint[] Pixels, int Width, int Height, short[] Audio, uint[] Registers, JsonElement Cpu, HardwareEvent[] RecentEvents)
{
    /// <summary>Captures the machine after <paramref name="frame"/> completed frames, with <paramref name="history"/>'s recent events.</summary>
    public static FrameSnapshot Capture(IMachine machine, int frame, HardwareHistory? history = null)
    {
        byte[] state = machine.CreateDiagnosticState();
        return new(FrameFingerprint.Capture(machine, frame, state), state, MachineInspector.InternalMemory(machine),
            MachineInspector.Palette(machine), MachineInspector.Sprites(machine), (uint[])machine.Pixels.Clone(),
            machine.PixelWidth, machine.PixelHeight, machine.Audio.ToArray(), machine.Cpu.State.Registers[..].ToArray(),
            JsonSerializer.SerializeToElement(machine.Cpu.State, DiagnosticJsonContext.Default.CpuState), history?.Events ?? []);
    }
}
