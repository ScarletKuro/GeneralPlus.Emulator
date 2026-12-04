// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

internal static class ToolProcess
{
    public static (int ExitCode, string Output, string Error) Run(string tool, string[] arguments, string? input = null)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            UseShellExecute = false, CreateNoWindow = true
        };
        foreach (string argument in new[] { "exec", "--runtimeconfig", Path.Combine(AppContext.BaseDirectory, "GeneralPlus.Diagnostics.Tests.runtimeconfig.json"),
            "--depsfile", Path.Combine(AppContext.BaseDirectory, "GeneralPlus.Diagnostics.Tests.deps.json"),
            Path.Combine(AppContext.BaseDirectory, tool + ".dll") }.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }
        using Process? process = Process.Start(start);
        Assert.NotNull(process);
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        if (!process.WaitForExit(60000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException(tool + " did not finish.");
        }
        return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
}
