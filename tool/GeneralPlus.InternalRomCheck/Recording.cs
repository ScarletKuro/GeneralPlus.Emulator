// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Scenarios;

namespace GeneralPlus.InternalRomCheck;

/// <summary>What one machine showed and played during a scenario.</summary>
/// <param name="Pictures">A hash of each frame's picture.</param>
/// <param name="Notes">The notes of its songs, in the order they start.</param>
/// <param name="Voices">Its recorded voices, in the order they start.</param>
internal sealed record Recording(ulong[] Pictures, List<Note> Notes, List<Voice> Voices)
{
    /// <summary>Plays a scenario from power-on.</summary>
    /// <param name="rom">The game's file.</param>
    /// <param name="script">The scenario.</param>
    /// <param name="internalRom">The words of the chip's internal ROM, or null for the model's services.</param>
    /// <param name="pictures">Where to write every tenth picture, or null.</param>
    public static Recording Play(string rom, string script, ushort[]? internalRom, string? pictures)
    {
        var session = new DiagnosticSession(rom, boot: null, save: null);
        if (session.Device.Machine is not Gpl162xx chip)
        {
            throw new InvalidDataException("The game is not for a GPL162xx.");
        }
        if (internalRom is not null)
        {
            chip.RunInternalRom(internalRom);
        }
        ReplayScenario scenario = ScenarioFile.Read(script, session.Controls);
        var playback = new ScenarioPlayback(scenario, new DeviceInputs(chip, session.Controls));
        var sound = new SoundRecorder(chip);
        var hashes = new ulong[scenario.Frames];
        for (int frame = 0; frame < hashes.Length; frame++)
        {
            sound.Frame = frame;
            playback.BeforeFrame(frame);
            chip.RunFrame();
            sound.NoteFinishedVoices();
            hashes[frame] = PersistenceHash.Compute(MemoryMarshal.AsBytes<uint>(chip.Pixels));
            if (pictures is not null && frame % 10 == 0)
            {
                PngWriter.Write(Path.Combine(pictures, $"{frame:d5}-{(internalRom is null ? "model" : "rom")}.png"), chip.Pixels, chip.PixelWidth, chip.PixelHeight);
            }
        }
        sound.Finish();
        return new Recording(hashes, sound.Notes, sound.Voices);
    }
}
