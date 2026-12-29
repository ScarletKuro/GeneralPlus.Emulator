// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Cards;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Slashes cards past a device's NFC reader.</summary>
public sealed class NfcInput(NfcReaderProfile profile, Gpl951xx machine)
{
    // Long enough for a game to notice the contact and read the card twice over.
    private const ulong SlashesPerSecond = 2;
    private NfcCardMaker? _maker;
    private ulong _end;
    private bool _started;
    private int _number;

    /// <summary>Whether a card is in the slot.</summary>
    public bool Moving { get; private set; }

    /// <summary>
    /// Puts a card into the slot. Without the secrets of a game with cards in the ROM, the
    /// contact closes but the reader finds nothing, as with a foreign card.
    /// </summary>
    public void Slash(int number)
    {
        _number = number;
        Present();
        profile.Contact.Apply(machine, true);
        _started = false;
        Moving = true;
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange => !Moving ? ulong.MaxValue : _started ? _end : 0;

    /// <summary>Takes the card out once it has passed.</summary>
    public void Sample(ulong cycles)
    {
        if (!Moving)
        {
            return;
        }
        if (!_started)
        {
            _started = true;
            _end = cycles + (((ITimedInputMachine)machine).CyclesPerSecond / SlashesPerSecond);
        }
        if (cycles >= _end)
        {
            Stop();
        }
    }

    /// <summary>Takes the card out.</summary>
    public void Stop()
    {
        Moving = false;
        machine.NfcReader?.Present(null);
        profile.Contact.Apply(machine, false);
    }

    /// <summary>An independent copy for a board, whose antenna stays empty until <see cref="PresentAgain"/>.</summary>
    internal NfcInput Copy(Gpl951xx board) => new(profile, board)
    {
        _end = _end,
        _started = _started,
        _number = _number,
        Moving = Moving
    };

    /// <summary>Puts a card that was passing back at the antenna; the reader has to start on it afresh.</summary>
    internal void PresentAgain()
    {
        if (Moving)
        {
            Present();
        }
    }

    private void Present()
    {
        _maker ??= NfcCardMaker.Find(machine.Bus.Flash.Data.Span);
        machine.NfcReader?.Present(_maker?.Make((byte)_number));
    }
}
