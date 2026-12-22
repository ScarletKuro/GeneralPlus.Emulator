// SPDX-License-Identifier: GPL-2.0-or-later
using System.Drawing.Imaging;
using System.Text.Json;
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.Chips.Gpl951;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private void WriteDiagnostics()
    {
        if (_options.CapturePath is not null)
        {
            using var image = new Bitmap(Width, Height);
            DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
            image.Save(_options.CapturePath, ImageFormat.Png);
        }
        if (_options.ReportPath is not null)
        {
            var spi = Machine as Gpl951xx;
            var report = new DesktopReport(
                BootMode: spi?.BootMode.ToString() ?? _controls.Cartridge.ToString().ToUpperInvariant(),
                Controls: _controls.Name,
                GamePath: Path.GetFullPath(_options.GamePath),
                SavePath: _options.SavePath is null ? null : Path.GetFullPath(_options.SavePath),
                Restored: _restored,
                InitialFrame: _initialFrame,
                FramesRun: _framesRun,
                Frames: Machine.Frames,
                Cycles: Machine.Cycles,
                Instructions: Machine.Instructions,
                Sleeping: Machine.Sleeping,
                ProgramCounter: Machine.Cpu.ProgramCounter,
                RtcTicks: spi?.Rtc.Ticks ?? 0,
                NonblackPixels: Machine.Pixels.Count(pixel => pixel != 0xff000000),
                Saved: _savedOnClose,
                AudioAvailable: _audio is not null,
                AudioError: _audioError,
                SamplesSubmitted: _audio?.SamplesSubmitted ?? 0,
                NonzeroSamples: _audio?.NonzeroSamples ?? 0,
                AudioUnderruns: _audio?.Underruns ?? 0,
                Volume: _volume.Value,
                Muted: _mute.Checked,
                Buttons: Machine.Buttons,
                FramebufferHash: PersistenceHash.Compute(System.Runtime.InteropServices.MemoryMarshal.AsBytes(Machine.Pixels.AsSpan())),
                CheckpointHash: PersistenceHash.Compute(Machine.CreateCheckpoint()));
            File.WriteAllText(_options.ReportPath, JsonSerializer.Serialize(report, DesktopReportJsonContext.Default.DesktopReport));
        }
    }
}
