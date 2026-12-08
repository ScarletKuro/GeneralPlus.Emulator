// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Files on the host, read by wwwroot/main.mjs: .NET under Node.js sees only
/// an in-memory file system, and reading through Node lets one published
/// build check any game.
/// </summary>
internal static partial class HostFiles
{
    private const string Module = "host-files";

    /// <summary>The bytes of the host file at <paramref name="path"/>, or null when there is none.</summary>
    [JSImport("read", Module)]
    public static partial byte[]? Read(string path);
}
