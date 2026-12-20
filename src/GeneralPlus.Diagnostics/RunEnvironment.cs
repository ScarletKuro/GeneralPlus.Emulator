// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using System.Runtime.InteropServices;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics;

/// <summary>Producer details kept outside deterministic trace identity so different builds can be compared.</summary>
public static class RunEnvironment
{
    /// <summary>Writes <c>run.json</c> to <paramref name="directory"/>: runtime, OS, architecture, source version and assembly hashes.</summary>
    public static void Write(string directory)
    {
        File.WriteAllText(Path.Combine(directory, "run.json"), DiagnosticJson.Serialize(
            new RunEnvironmentReport(1, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
                RuntimeInformation.ProcessArchitecture.ToString(),
                typeof(Gpl951xx).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                new[] { typeof(Gpl951xx).Assembly, typeof(DeviceInputs).Assembly, typeof(RunEnvironment).Assembly }
                    .ToDictionary(assembly => assembly.GetName().Name!, HashAssembly)),
            DiagnosticJsonContext.Default.RunEnvironmentReport));
    }

    // Assembly.Location is empty in single-file and AOT builds; the files sit beside the app.
    private static string HashAssembly(Assembly assembly)
    {
        string path = Path.Combine(AppContext.BaseDirectory, assembly.GetName().Name + ".dll");
        return File.Exists(path) ? TraceMetadata.HashFile(path) : "unavailable";
    }
}
