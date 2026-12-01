// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;
using GeneralPlus.Core.Cpu;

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
    public Dictionary<string, ushort> PortDefaults { get; init; } = new();
    public Dictionary<string, InputSignal[]> Directions { get; init; } = new();
    public DisplayProfile Display { get; init; } = new();
    public FlashProfile Flash { get; init; } = new();
    [JsonConverter(typeof(JsonStringEnumConverter<InstructionTiming>))]
    public InstructionTiming CpuTiming { get; init; }
    public FingerProfile? Finger { get; init; }
    public MicrophoneProfile? Microphone { get; init; }
    public SwordProfile? Sword { get; init; }
    public MotionProfile? Motion { get; init; }
    public RotaryProfile? Rotary { get; init; }
    public SelectorProfile? Selector { get; init; }
}
