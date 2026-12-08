// SPDX-License-Identifier: GPL-2.0-or-later
#if RUNTIMEBENCH_BROWSER
using System.Runtime.InteropServices.JavaScript;
#endif

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// Reads the game and save. Native AOT reads them directly; .NET under
/// Node.js sees only an in-memory file system, so the WebAssembly build
/// reads them through wwwroot/main.mjs. Either way one published build runs
/// any game.
/// </summary>
internal static partial class HostFiles
{
    /// <summary>The bytes of the host file at <paramref name="path"/>, or null when there is none.</summary>
    public static byte[]? Read(string path)
    {
#if RUNTIMEBENCH_BROWSER
        return ReadThroughHost(path);
#else
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
#endif
    }

#if RUNTIMEBENCH_BROWSER
    [JSImport("read", "host-files")]
    private static partial byte[]? ReadThroughHost(string path);
#endif
}
