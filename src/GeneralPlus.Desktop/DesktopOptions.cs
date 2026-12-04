// SPDX-License-Identifier: GPL-2.0-or-later
using BootMode = GeneralPlus.Core.Hardware.BootMode;

namespace GeneralPlus.Desktop;

internal sealed class DesktopOptions
{
    public string BootPath { get; private set; } = "";
    public BootMode BootMode { get; private set; } = BootMode.Independent;
    public string GamePath { get; private set; } = "";
    public string? SavePath { get; private set; }
    public string OfflineTime { get; private set; } = "ask";
    public bool ColdBoot { get; private set; }
    public bool Stereo { get; private set; }
    public bool Muted { get; private set; }
    public int Volume { get; private set; } = 50;
    public int? FrameLimit { get; private set; }
    public string? InputPath { get; private set; }
    public string? RecordPath { get; private set; }
    public string? ReportPath { get; private set; }
    public string? CapturePath { get; private set; }
    public string Controls { get; private set; } = "auto";
    public string ProfilesPath { get; private set; } = Path.Combine(AppContext.BaseDirectory, "profiles");
    public string BindingsPath { get; private set; } = Path.Combine(AppContext.BaseDirectory, "bindings.json");

    public DesktopOptions WithSelection(string gamePath, BootMode bootMode, string bootPath, string? savePath)
    {
        return new DesktopOptions
        {
            GamePath = string.IsNullOrWhiteSpace(gamePath) ? "" : Path.GetFullPath(gamePath),
            BootMode = bootMode,
            BootPath = string.IsNullOrWhiteSpace(bootPath) ? "" : Path.GetFullPath(bootPath),
            SavePath = savePath,
            OfflineTime = OfflineTime,
            Stereo = Stereo,
            Muted = Muted,
            Volume = Volume,
            FrameLimit = FrameLimit,
            RecordPath = RecordPath,
            ReportPath = ReportPath,
            CapturePath = CapturePath,
            Controls = Controls,
            ProfilesPath = ProfilesPath,
            BindingsPath = BindingsPath
        };
    }

    public DesktopOptions WithControls(string controls)
    {
        DesktopOptions options = WithSelection(GamePath, BootMode, BootPath, SavePath);
        options.Controls = controls;
        options.ColdBoot = ColdBoot;
        options.InputPath = InputPath;
        return options;
    }

    public static DesktopOptions Parse(string[] arguments)
    {
        var options = new DesktopOptions();
        bool explicitSave = false;
        bool explicitOfflineTime = false;
        for (int index = 0; index < arguments.Length; index++)
        {
            string option = arguments[index];
            string Value()
            {
                index++;
                if (index >= arguments.Length)
                {
                    throw new ArgumentException($"Missing value for {option}.");
                }
                return arguments[index];
            }

            switch (option)
            {
                case "--boot":
                    options.BootPath = Value();
                    break;
                case "--bios":
                    options.BootMode = Value() switch
                    {
                        "rom" => BootMode.ReferenceRom,
                        "independent" => BootMode.Independent,
                        _ => throw new ArgumentException("BIOS mode must be rom or independent.")
                    };
                    break;
                case "--rom":
                    options.GamePath = Value();
                    break;
                case "--controls":
                    options.Controls = Value();
                    if (string.IsNullOrWhiteSpace(options.Controls))
                    {
                        throw new ArgumentException("Controls must be auto or a profile id.");
                    }
                    break;
                case "--profiles":
                    options.ProfilesPath = Path.GetFullPath(Value());
                    break;
                case "--bindings":
                    options.BindingsPath = Path.GetFullPath(Value());
                    break;
                case "--save":
                    options.SavePath = Value();
                    explicitSave = true;
                    break;
                case "--no-save":
                    options.SavePath = null;
                    explicitSave = true;
                    break;
                case "--cold-boot":
                    options.ColdBoot = true;
                    break;
                case "--offline-time":
                    explicitOfflineTime = true;
                    options.OfflineTime = Value();
                    if (options.OfflineTime is not ("ask" or "keep" or "advance"))
                    {
                        throw new ArgumentException("Offline time must be ask, keep or advance.");
                    }
                    break;
                case "--stereo":
                    options.Stereo = true;
                    break;
                case "--mute":
                    options.Muted = true;
                    break;
                case "--volume":
                    options.Volume = int.Parse(Value());
                    if (options.Volume is < 0 or > 100)
                    {
                        throw new ArgumentException("Volume must be 0..100.");
                    }
                    break;
                case "--frames":
                    options.FrameLimit = int.Parse(Value());
                    if (options.FrameLimit <= 0)
                    {
                        throw new ArgumentException("Frame limit must be positive.");
                    }
                    break;
                case "--input":
                    options.InputPath = Value();
                    break;
                case "--record":
                    options.RecordPath = Value();
                    break;
                case "--report":
                    options.ReportPath = Value();
                    break;
                case "--capture":
                    options.CapturePath = Value();
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {option}.");
            }
        }
        if (options.InputPath is string input && File.ReadAllText(input).TrimStart().StartsWith('{'))
        {
            var scenario = GeneralPlus.Diagnostics.DiagnosticJson.Deserialize<GeneralPlus.Diagnostics.ReplayScenario>(File.ReadAllText(input));
            scenario.Validate();
            if (!explicitOfflineTime)
            {
                options.OfflineTime = "keep";
            }
            if (!explicitSave && scenario.InitialSave is string initial)
            {
                options.SavePath = Path.GetFullPath(initial, Path.GetDirectoryName(Path.GetFullPath(input))!);
                explicitSave = true;
            }
            options.FrameLimit ??= scenario.Frames;
            if (options.Controls == "auto" && scenario.Profile is string profile)
            {
                options.Controls = profile;
            }
        }
        if (!explicitSave)
        {
            string game = Path.GetFileNameWithoutExtension(options.GamePath);
            string mode = options.BootMode == BootMode.Independent ? "-independent" : "";
            string saveRoot = Path.Combine(AppContext.BaseDirectory, "Saves");
            options.SavePath = Path.Combine(saveRoot, string.IsNullOrEmpty(game)
                ? "default.sav" : game + "-managed" + mode + ".sav");
        }
        return options;
    }
}
