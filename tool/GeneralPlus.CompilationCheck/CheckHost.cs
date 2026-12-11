// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Web.Compilation;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// The browser host: the web app's block compiler, and files on the host
/// read by wwwroot/main.mjs. .NET under Node.js sees only an in-memory file
/// system, and reading through Node lets one published build check any game.
/// </summary>
internal static partial class CheckHost
{
    private const string Module = "host-files";

    /// <summary>The compiler to check, or null when this runtime cannot run generated code.</summary>
    /// <param name="programs">Whether it runs the regression and random programs, which compile at the browser's threshold anyway.</param>
    public static BlockCompiler? CreateCompiler(bool programs)
    {
        return BrowserBlockCompiler.Create();
    }

    /// <summary>The bytes of the host file at <paramref name="path"/>, or null when there is none.</summary>
    [JSImport("read", Module)]
    public static partial byte[]? ReadFile(string path);
}
