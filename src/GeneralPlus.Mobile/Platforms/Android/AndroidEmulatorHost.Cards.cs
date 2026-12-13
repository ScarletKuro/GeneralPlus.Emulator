// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Interface;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    private CardLibrary? _cards;
    private CardLibrary Cards => _cards ??= new CardFileStorage(System.IO.Path.Combine(FileSystem.AppDataDirectory, "cards")).CreateLibrary();

    public Task<CardSlotState> CardAsync(CardCommand command)
    {
        return RunAsync(() =>
        {
            if (_session?.Controls.Definition.CardSlot is null)
            {
                throw new EmulatorHostException("This device has no card slot.");
            }
            CardSlotState result = Cards.ExecuteAsync(_session.Machine, command).GetAwaiter().GetResult();
            _session.Save();
            return result;
        });
    }
}
