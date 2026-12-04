// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.GameTrace;

internal sealed class TraceOptions
{
    public string Rom { get; private set; } = "";
    public string? Boot { get; private set; }
    public int Seconds { get; private set; } = 20;
    public string? Output { get; private set; }
    public string? Expect { get; private set; }
    public int? MaxHostMilliseconds { get; private set; }
    public string? Script { get; private set; }
    public string? Save { get; private set; }
    public string Profile { get; private set; } = "auto";
    public string? Diagnostics { get; private set; }
    public string? ExpectFrames { get; private set; }

    public static TraceOptions Parse(string[] arguments)
    {
        var options = new TraceOptions();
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
                case "--script":
                    options.Script = Value();
                    break;
                case "--save":
                    options.Save = Value();
                    break;
                case "--profile":
                    options.Profile = Value();
                    break;
                case "--diagnostics":
                    options.Diagnostics = Value();
                    break;
                case "--expect-frames":
                    options.ExpectFrames = Value();
                    break;
                case "--rom":
                    options.Rom = Value();
                    break;
                case "--boot":
                    options.Boot = Value();
                    break;
                case "--seconds":
                    options.Seconds = int.Parse(Value());
                    if (options.Seconds <= 0)
                    {
                        throw new ArgumentException("Seconds must be positive.");
                    }
                    break;
                case "--output":
                    options.Output = Value();
                    break;
                case "--expect":
                    options.Expect = Value();
                    break;
                case "--max-host-ms":
                    options.MaxHostMilliseconds = int.Parse(Value());
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {option}.");
            }
        }
        if (options.Rom.Length == 0)
        {
            throw new ArgumentException("--rom is required.");
        }
        if (options.Output is not null)
        {
            if (options.Script is string script && File.ReadAllText(script).TrimStart().StartsWith('{'))
            {
                var scenario = GeneralPlus.Diagnostics.DiagnosticJson.Deserialize<GeneralPlus.Diagnostics.ReplayScenario>(File.ReadAllText(script));
                if (options.Save is null && scenario.InitialSave is string initial)
                {
                    options.Save = Path.GetFullPath(initial, Path.GetDirectoryName(Path.GetFullPath(script))!);
                }
            }
            foreach (string? source in new[] { options.Rom, options.Boot, options.Save, options.Script, options.Expect, options.ExpectFrames })
            {
                if (source is not null && Path.GetFullPath(source).Equals(Path.GetFullPath(options.Output), StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("Trace output must not overwrite an input or baseline.");
                }
            }
        }
        return options;
    }
}
