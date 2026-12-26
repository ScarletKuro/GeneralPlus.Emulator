// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.Web.Interop;

/// <summary>
/// Calls from the emulation worker's .NET runtime into wwwroot/js/worker.js,
/// which registers these functions as the "worker" module.
/// </summary>
internal static partial class WorkerBridge
{
    public const string Module = "worker";

    /// <summary>Present a frame of RGBA bytes on the worker's canvas.</summary>
    [JSImport("drawFrame", Module)]
    public static partial void DrawFrame([JSMarshalAs<JSType.MemoryView>] Span<byte> rgba, int width, int height);

    /// <summary>Send one frame of 16-bit mono samples at 48 kHz, as bytes, to the audio worklet.</summary>
    [JSImport("queueAudio", Module)]
    public static partial void QueueAudio([JSMarshalAs<JSType.MemoryView>] Span<byte> samples);

    /// <summary>The stored save container as a JavaScript byte array, or null; read it with <see cref="BytesOf"/>.</summary>
    /// <remarks>A promise of an array cannot be marshalled directly, so the bytes come back as an object first.</remarks>
    [JSImport("loadSave", Module)]
    public static partial Task<JSObject?> LoadSave(string key);

    /// <summary>Copy a JavaScript byte array into .NET.</summary>
    [JSImport("bytesOf", Module)]
    public static partial byte[] BytesOf(JSObject bytes);

    /// <summary>Keys of stored entries starting with a prefix, one per line.</summary>
    [JSImport("listSaveKeys", Module)]
    public static partial Task<string> ListSaveKeys(string prefix);

    [JSImport("storeSave", Module)]
    public static partial Task StoreSave(string key, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> container);

    /// <summary>Store an imported save together with the one it replaces: both or neither.</summary>
    [JSImport("storeImportedSave", Module)]
    public static partial Task StoreImportedSave(string key, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> container,
        string previousKey, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> previous);

    /// <summary>Hand a save container to the page, which offers it as a download.</summary>
    [JSImport("postSaveFile", Module)]
    public static partial void PostSaveFile([JSMarshalAs<JSType.MemoryView>] Span<byte> container, string fileName);

    /// <summary>A status line for the page.</summary>
    [JSImport("postStatus", Module)]
    public static partial void PostStatus(string text);

    /// <summary>Emulation stopped with a fault; the page shows the reason.</summary>
    [JSImport("postStopped", Module)]
    public static partial void PostStopped(string reason);

    /// <summary>Send a packet to the other player.</summary>
    [JSImport("sendLinkPacket", Module)]
    public static partial void SendLinkPacket([JSMarshalAs<JSType.MemoryView>] Span<byte> packet);

    /// <summary>
    /// Block until packets from the other player arrive, each after its 16-bit length; empty when
    /// the time passed first, or null when this browser cannot wait.
    /// </summary>
    [JSImport("waitForLinkPackets", Module)]
    public static partial byte[]? WaitForLinkPackets(int milliseconds);

    /// <summary>The device was turned over or back.</summary>
    [JSImport("postTurnedOver", Module)]
    public static partial void PostTurnedOver(bool turnedOver);

    /// <summary>The game switched the barcode reader on or off.</summary>
    [JSImport("postCardReader", Module)]
    public static partial void PostCardReader(bool on);

    /// <summary>The last second's frame rate, frame times and garbage-collection figures.</summary>
    [JSImport("postStats", Module)]
    public static partial void PostStats(double framesPerSecond, double averageFrameTime, double worstFrameTime, double worstGap,
        int collections, double allocatedKilobytes);
}
