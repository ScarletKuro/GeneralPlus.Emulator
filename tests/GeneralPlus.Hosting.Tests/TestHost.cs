// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting.Tests;

/// <summary>A host on one square board that keeps what the machine puts out.</summary>
internal sealed class TestHost(TestOutput output, string directory) : LocalEmulatorHost(output, directory)
{
    public int SaveInterval { get; init; } = 900;

    protected override int FramesPerSave => SaveInterval;

    public (string Name, byte[] Container)? Exported { get; private set; }

    protected override DeviceProfileCatalog LoadProfiles() => DeviceProfileCatalog.Load([("gpl951xx/board.json", """
        {"id":"board","name":"Board: one","isDefault":true,"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
        """)]);

    protected override IAudioOutput CreateAudio() => output;

    protected override Task ExportAsync(string title, string fileName, byte[] contents)
    {
        Exported = (fileName, contents);
        return Task.CompletedTask;
    }
}
