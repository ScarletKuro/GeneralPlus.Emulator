// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using GeneralPlus.Compilation.Wasm;

namespace GeneralPlus.Web.Compilation;

/// <summary>
/// Runs generated WebAssembly in the browser runtime: JavaScript
/// (<c>compiled-code.js</c>) instantiates modules against the runtime's memory
/// and adds their function to its function table; a C helper linked into the
/// runtime calls the table entry.
/// </summary>
/// <remarks>
/// The table and memory are reached through internals of the .NET WebAssembly
/// runtime, so <see cref="Create"/> self-tests the compiler and returns null if
/// anything fails: an SDK change can make emulation slower, never wrong.
/// </remarks>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserBlockCompiler : WasmBlockCompiler
{
    private const string Module = "compiled-code";

    private BrowserBlockCompiler()
    {
    }

    /// <summary>A working compiler, or null when generated code cannot run here.</summary>
    public static BrowserBlockCompiler? Create()
    {
        try
        {
            if (!IsAvailable())
            {
                return null;
            }
        }
        catch (JSException)
        {
            return null;
        }
        var compiler = new BrowserBlockCompiler();
        return compiler.SelfTest() ? compiler : null;
    }

    protected override int Install(byte[] module)
    {
        return InstallModule(module);
    }

    public override void Release(int function)
    {
        ReleaseFunction(function);
    }

    public override int Run(int function, nint context)
    {
        return RunFunction(function, (int)context);
    }

    [JSImport("isAvailable", Module)]
    private static partial bool IsAvailable();

    [JSImport("install", Module)]
    private static partial int InstallModule(byte[] module);

    [JSImport("release", Module)]
    private static partial void ReleaseFunction(int function);

    // Generated code neither allocates nor calls managed code.
    [DllImport("compiled_code", EntryPoint = "gp_compiled_run")]
    [SuppressGCTransition]
    private static extern int RunFunction(int function, int context);
}
