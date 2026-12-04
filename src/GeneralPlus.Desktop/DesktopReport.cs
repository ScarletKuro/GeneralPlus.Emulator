// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

/// <summary>
/// The --report file written on close: the session, machine time, audio
/// statistics and hashes of the frame buffer and checkpoint, for tests and
/// troubleshooting.
/// </summary>
internal sealed record DesktopReport(
    string BootMode,
    string Controls,
    string GamePath,
    string? SavePath,
    bool Restored,
    ulong InitialFrame,
    int FramesRun,
    ulong Frames,
    ulong Cycles,
    ulong Instructions,
    bool Sleeping,
    uint ProgramCounter,
    ulong RtcTicks,
    int NonblackPixels,
    bool Saved,
    bool AudioAvailable,
    string? AudioError,
    long SamplesSubmitted,
    long NonzeroSamples,
    long AudioUnderruns,
    int Volume,
    bool Muted,
    ushort[] Buttons,
    ulong FramebufferHash,
    ulong CheckpointHash);
