// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Devices;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

internal sealed partial class WorkerEmulator
{
    // Knows what is stored of the running session's card, so a session about to replace it brings another.
    private CardLibrary _cards = CreateCardLibrary();

    private static CardLibrary CreateCardLibrary() => new(LoadCardAsync, StoreCardAsync, ListCardKeysAsync);

    public async Task<CardSlotState> CardAsync(CardCommand command)
    {
        await EnterSaveGateAsync();
        try
        {
            // Taken inside the gate: an import or open may have replaced the session while this waited.
            BrowserSession session = _session ?? throw new InvalidOperationException("Open a game first.");
            Devices.Profiles.CardSlotProfile slot = session.Controls.CardSlot
                ?? throw new InvalidOperationException("This device has no card slot.");
            CardSlotState result = await _cards.ExecuteAsync(session.Machine, slot, command);
            await session.SaveAsync();
            return result;
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private static async Task<byte[]?> LoadCardAsync(string key)
    {
        try
        {
            using JSObject? bytes = await WorkerBridge.LoadSave(key);
            return bytes is null ? null : WorkerBridge.BytesOf(bytes);
        }
        catch (JSException exception)
        {
            // What the card library expects of storage that fails.
            throw new IOException(exception.Message, exception);
        }
    }

    private static Task StoreCardAsync(string key, byte[] bytes) => WorkerBridge.StoreSave(key, bytes);

    private static async Task<IReadOnlyList<string>> ListCardKeysAsync(string prefix)
    {
        string keys = await WorkerBridge.ListSaveKeys(prefix);
        return keys.Length == 0 ? [] : keys.Split('\n');
    }
}
