// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.Web.Interop;

/// <summary>
/// Calls into wwwroot/js/page.js, the page's browser host: the emulation
/// worker, its audio and downloads (WebEmulatorHost).
/// </summary>
internal static partial class PageBridge
{
    public const string Module = "page";
    public const string ModulePath = "../js/page.js";

    /// <summary>Start the emulation worker with the device profiles; resolves with whether it can run compiled code.</summary>
    [JSImport("start", Module)]
    public static partial Task<bool> Start(string canvasId, string[] profileNames, string[] profileTexts, bool compiledCode);

    /// <summary>Open a game image in the worker; resolves with the status line.</summary>
    [JSImport("openGame", Module)]
    public static partial Task<string?> OpenGame(byte[] rom, string sha1, string sha256, string profile, bool discardUnsaved);

    /// <summary>The SHA1 and SHA-256 of a ROM in upper-case hexadecimal, separated by a space; empty where the browser offers none.</summary>
    [JSImport("fingerprint", Module)]
    public static partial Task<string> Fingerprint(byte[] rom);

    [JSImport("selectProfile", Module)]
    public static partial Task<string> SelectProfile(string profile);

    /// <summary>Continue the open game from a save container; resolves with the status line.</summary>
    /// <summary>The names and files of the profiles the player imported, in turn, as a JSON array.</summary>
    [JSImport("loadImportedProfiles", Module)]
    public static partial string LoadImportedProfiles();

    /// <summary>Keeps a profile's file under its name, or forgets it when there is none.</summary>
    [JSImport("storeImportedProfile", Module)]
    public static partial void StoreImportedProfile(string name, string? text);

    [JSImport("useImportedProfiles", Module)]
    public static partial Task UseImportedProfiles(string[] names, string[] texts);

    [JSImport("exportProfile", Module)]
    public static partial void ExportProfile(string fileName, string text);

    [JSImport("importSave", Module)]
    public static partial Task<string> ImportSave(byte[] container);

    [JSImport("hasPreviousSave", Module)]
    public static partial Task<bool> HasPreviousSave();

    [JSImport("restorePreviousSave", Module)]
    public static partial Task<string> RestorePreviousSave();

    [JSImport("coldBoot", Module)]
    public static partial Task<string> ColdBoot();

    /// <summary>Save, then download the save container.</summary>
    [JSImport("exportSave", Module)]
    public static partial Task ExportSave();

    [JSImport("card", Module)]
    public static partial Task<string> Card(byte[] command);

    [JSImport("setInput", Module)]
    public static partial void SetInput(int input, bool down);

    [JSImport("setTouchRegion", Module)]
    public static partial void SetTouchRegion(int region);

    [JSImport("selectAccessory", Module)]
    public static partial void SelectAccessory(int index);

    [JSImport("sendInput", Module)]
    public static partial void SendInput(string action, int value);

    [JSImport("setDeviceMotion", Module)]
    public static partial Task<int> SetDeviceMotion(int use, bool requestPermission);

    [JSImport("turnHandle", Module)]
    public static partial void TurnHandle(int detents);

    /// <summary>Whether the browser has what a link that waits inside a frame needs.</summary>
    [JSImport("canWaitForLink", Module)]
    public static partial bool CanWaitForLink();

    [JSImport("inviteLink", Module)]
    public static partial Task<string> InviteLink();

    [JSImport("answerLink", Module)]
    public static partial Task<string> AnswerLink(string invite);

    [JSImport("acceptLink", Module)]
    public static partial Task AcceptLink(string reply);

    [JSImport("closeLink", Module)]
    public static partial void CloseLink();

    [JSImport("setPaused", Module)]
    public static partial void SetPaused(bool paused);

    [JSImport("setMuted", Module)]
    public static partial void SetMuted(bool muted);

    [JSImport("setVolume", Module)]
    public static partial void SetVolume(float gain);

    [JSImport("save", Module)]
    public static partial void Save();

    [JSImport("setCompiledCode", Module)]
    public static partial void SetCompiledCode(bool enabled);
}
