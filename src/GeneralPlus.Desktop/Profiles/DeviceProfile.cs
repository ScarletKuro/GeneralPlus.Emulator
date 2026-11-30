// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class DeviceProfile
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsDefault { get; init; }
    public string[] RomSha1 { get; init; } = [];
    public Dictionary<string, InputSignal[]> Buttons { get; init; } = new();
    public Dictionary<string, string> Labels { get; init; } = new();
    public string Help { get; init; } = "";
    public FingerProfile? Finger { get; init; }
    public MicrophoneProfile? Microphone { get; init; }
    public SwordProfile? Sword { get; init; }
}
