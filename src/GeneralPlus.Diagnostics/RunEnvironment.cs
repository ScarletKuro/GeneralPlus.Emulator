// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using System.Runtime.InteropServices;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics;

/// <summary>Producer details kept outside deterministic trace identity so different builds can be compared.</summary>
public static class RunEnvironment
{
    public static void Write(string directory)
    {
        File.WriteAllText(Path.Combine(directory, "run.json"), DiagnosticJson.Serialize(new
        {
            Version = 1,
            Runtime = RuntimeInformation.FrameworkDescription,
            OS = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            SourceVersion = typeof(Gpl951xx).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            Assemblies = new[] { typeof(Gpl951xx).Assembly, typeof(DeviceInputs).Assembly, typeof(RunEnvironment).Assembly }
                .ToDictionary(assembly => assembly.GetName().Name!, assembly => TraceMetadata.HashFile(assembly.Location))
        }));
    }
}
