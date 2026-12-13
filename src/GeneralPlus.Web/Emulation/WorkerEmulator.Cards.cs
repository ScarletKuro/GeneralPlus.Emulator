// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Devices;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

internal sealed partial class WorkerEmulator
{
    private readonly CardLibrary _cards = new(LoadCardAsync, StoreCardAsync);

    public async Task<CardSlotState> CardAsync(CardCommand command)
    {
        BrowserSession session = _session ?? throw new InvalidOperationException("Open a game first.");
        if (session.Controls.Definition.CardSlot is null)
        {
            throw new InvalidOperationException("This device has no card slot.");
        }
        CardSlotState result = await _cards.ExecuteAsync(session.Machine, command);
        await session.SaveAsync();
        return result;
    }

    private static async Task<byte[]?> LoadCardAsync(string key)
    {
        using JSObject? bytes = await WorkerBridge.LoadSave(key);
        return bytes is null ? null : WorkerBridge.BytesOf(bytes);
    }

    private static Task StoreCardAsync(string key, byte[] bytes) => WorkerBridge.StoreSave(key, bytes);
}
