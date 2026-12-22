// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Diagnostics.Scenarios;

namespace GeneralPlus.Replay;

internal sealed class ReplayOptions
{
    public string Rom { get; private set; } = "";

    public string? Boot { get; private set; }

    /// <summary>A save container to resume from; without one the game boots.</summary>
    public string? Save { get; private set; }

    /// <summary>A scenario or text script; without one the attract input plays for <see cref="Seconds"/>.</summary>
    public string? Script { get; private set; }

    /// <summary>Emulated seconds of attract input when there is no script.</summary>
    public int Seconds { get; private set; } = 20;

    /// <summary>Directory for screenshots, frames.csv, report.json and diagnostics; optional.</summary>
    public string? Output { get; private set; }

    /// <summary>Profile id, or "auto" to detect it from the ROM as the frontends do.</summary>
    public string Profile { get; private set; } = "auto";

    public string? Profiles { get; private set; }

    /// <summary>RAM word addresses whose values are recorded after every frame.</summary>
    public IReadOnlyList<uint> Watches { get; private set; } = [];

    /// <summary>Times the run repeats; frame times are the fastest of all runs.</summary>
    public int Repeat { get; private set; } = 1;

    /// <summary>Writes the per-frame archive to the output directory.</summary>
    public bool Diagnostics { get; private set; }

    /// <summary>A per-frame archive, or the directory holding one, that every frame must match.</summary>
    public string? Expect { get; private set; }

    /// <summary>File receiving one fingerprint line per emulated second.</summary>
    public string? Trace { get; private set; }

    /// <summary>An earlier trace whose fingerprints every second must match.</summary>
    public string? ExpectTrace { get; private set; }

    /// <summary>Fails the run when any emulated second takes longer on the host.</summary>
    public int? MaxHostMilliseconds { get; private set; }

    public string? ExportSave { get; private set; }

    /// <summary>A new WAV file receiving the last run's audio, as the frontends receive it.</summary>
    public string? Audio { get; private set; }

    /// <summary>Compares every frame with a second machine executing instruction by instruction.</summary>
    public bool StepCheck { get; private set; }

    /// <summary>Whether an option compares or saves complete machine states, which only GPL951xx sessions have.</summary>
    public bool NeedsCheckpoints => Diagnostics || StepCheck || Expect is not null || Repeat > 1 || ExportSave is not null;

    public static ReplayOptions Parse(string[] arguments)
    {
        var options = new ReplayOptions();
        bool seconds = false;
        for (int index = 0; index < arguments.Length; index++)
        {
            string option = arguments[index];
            string Value()
            {
                if (++index >= arguments.Length)
                {
                    throw new ArgumentException($"Missing value for {option}.");
                }
                return arguments[index];
            }

            switch (option)
            {
                case "--rom":
                    options.Rom = Value();
                    break;
                case "--boot":
                    options.Boot = Value();
                    break;
                case "--save":
                    options.Save = Value();
                    break;
                case "--script":
                    options.Script = Value();
                    break;
                case "--scenario":
                    options.Script = Path.Combine(AppContext.BaseDirectory, "scenarios", Value() + ".json");
                    break;
                case "--seconds":
                    options.Seconds = Positive(option, Value());
                    seconds = true;
                    break;
                case "--output":
                    options.Output = Value();
                    break;
                case "--profile":
                    options.Profile = Value();
                    break;
                case "--profiles":
                    options.Profiles = Value();
                    break;
                case "--watch":
                    options.Watches = ParseAddresses(Value());
                    break;
                case "--repeat":
                    options.Repeat = Positive(option, Value());
                    break;
                case "--diagnostics":
                    options.Diagnostics = true;
                    break;
                case "--expect":
                    options.Expect = Value();
                    if (Directory.Exists(options.Expect))
                    {
                        options.Expect = Path.Combine(options.Expect, "frames.jsonl.gz");
                    }
                    break;
                case "--trace":
                    options.Trace = Value();
                    break;
                case "--expect-trace":
                    options.ExpectTrace = Value();
                    break;
                case "--max-host-ms":
                    options.MaxHostMilliseconds = Positive(option, Value());
                    break;
                case "--export-save":
                    options.ExportSave = Value();
                    break;
                case "--audio":
                    options.Audio = Value();
                    break;
                case "--step-check":
                    options.StepCheck = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {option}.");
            }
        }
        if (options.Rom.Length == 0)
        {
            throw new ArgumentException("--rom is required.");
        }
        if (seconds && options.Script is not null)
        {
            throw new ArgumentException("--seconds applies to the attract input; a script sets its own length.");
        }
        if (options.Output is null && (options.Diagnostics || options.Expect is not null || options.Repeat > 1))
        {
            throw new ArgumentException("--diagnostics, --expect and --repeat need --output for the frame archive and divergence report.");
        }
        if (options.Script is not null && ScenarioFile.TryReadJson(options.Script) is { } scenario)
        {
            if (options.Save is null && scenario.InitialSave is string initial)
            {
                options.Save = Path.GetFullPath(initial, Path.GetDirectoryName(Path.GetFullPath(options.Script))!);
            }
        }
        return options;
    }

    /// <summary>Files the run reads; no output may replace one.</summary>
    public string?[] Inputs => [Rom, Boot, Save, Script, Expect, ExpectTrace];

    private static int Positive(string option, string text)
    {
        int value = int.Parse(text, CultureInfo.InvariantCulture);
        return value > 0 ? value : throw new ArgumentException($"{option} must be positive.");
    }

    /// <summary>Comma-separated hexadecimal word addresses, such as "1726,1727".</summary>
    private static uint[] ParseAddresses(string text)
    {
        return text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(address => uint.Parse(address.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? address[2..] : address,
                NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            .ToArray();
    }
}
