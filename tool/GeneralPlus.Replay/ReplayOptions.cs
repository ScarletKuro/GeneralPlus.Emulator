// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.Replay;

internal sealed class ReplayOptions
{
    public string Rom { get; private set; } = "";

    public string? Boot { get; private set; }

    /// <summary>A save container to resume from; without one the game boots.</summary>
    public string? Save { get; private set; }

    public string Script { get; private set; } = "";

    public string Output { get; private set; } = "";

    /// <summary>Profile id, or "auto" to detect it from the ROM as the frontends do.</summary>
    public string Profile { get; private set; } = "auto";

    /// <summary>RAM word addresses whose values are recorded after every frame.</summary>
    public IReadOnlyList<uint> Watches { get; private set; } = [];

    /// <summary>Times the script runs; frame times are the fastest of all runs.</summary>
    public int Repeat { get; private set; } = 1;

    public bool Diagnostics { get; private set; }
    public string? Expect { get; private set; }
    public string? ExportSave { get; private set; }
    public string? Profiles { get; private set; }

    public static ReplayOptions Parse(string[] arguments)
    {
        var options = new ReplayOptions();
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
                    string name = Value();
                    options.Script = Path.Combine(AppContext.BaseDirectory, "scenarios", name + ".json");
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
                case "--export-save":
                    options.ExportSave = Value();
                    break;
                case "--profiles":
                    options.Profiles = Value();
                    break;
                case "--output":
                    options.Output = Value();
                    break;
                case "--profile":
                    options.Profile = Value();
                    break;
                case "--watch":
                    options.Watches = ParseAddresses(Value());
                    break;
                case "--repeat":
                    options.Repeat = int.Parse(Value(), CultureInfo.InvariantCulture);
                    if (options.Repeat <= 0)
                    {
                        throw new ArgumentException("--repeat must be positive.");
                    }
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {option}.");
            }
        }
        if (options.Rom.Length == 0 || options.Script.Length == 0 || options.Output.Length == 0)
        {
            throw new ArgumentException("--rom, --script and --output are required.");
        }
        if (File.ReadAllText(options.Script).TrimStart().StartsWith('{'))
        {
            var scenario = GeneralPlus.Diagnostics.DiagnosticJson.Deserialize<GeneralPlus.Diagnostics.ReplayScenario>(File.ReadAllText(options.Script));
            scenario.Validate();
            if (options.Save is null && scenario.InitialSave is string initial)
            {
                options.Save = Path.GetFullPath(initial, Path.GetDirectoryName(Path.GetFullPath(options.Script))!);
            }
            if (options.Profile == "auto" && scenario.Profile is string profile)
            {
                options.Profile = profile;
            }
        }
        return options;
    }

    /// <summary>Comma-separated hexadecimal word addresses, such as "1726,1727".</summary>
    private static uint[] ParseAddresses(string text)
    {
        return text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(address => uint.Parse(address.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? address[2..] : address,
                NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            .Select(address => address < 0x7000 ? address : throw new ArgumentException("Watches must be plain RAM below word address 0x7000."))
            .ToArray();
    }
}
