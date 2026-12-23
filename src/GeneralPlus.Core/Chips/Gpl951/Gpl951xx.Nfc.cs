// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    /// <summary>The NFC reader on SPI0, or null without one.</summary>
    public NfcReader? NfcReader { get; private set; }

    /// <summary>Connects an NFC reader to SPI0, selected by a low level on this pin.</summary>
    public void ConfigureNfcReader(int port, int bit)
    {
        ConfigureRemovableFlash(port, bit);
        NfcReader ??= new NfcReader();
    }

    /// <summary>Disconnects the NFC reader.</summary>
    public void DisconnectNfcReader()
    {
        if (NfcReader is not null)
        {
            NfcReader = null;
            ConfigureRemovableFlash();
        }
    }

    // Which pin selects the reader is wiring, which the host configures.
    private void ArchiveNfcReader(SessionArchive archive)
    {
        if (!archive.Boolean(NfcReader is not null))
        {
            NfcReader?.Reset();
            return;
        }
        (NfcReader ??= new NfcReader()).Archive(archive);
        _spi0Selected = archive.Boolean(_spi0Selected);
        archive.Queue(_spi0Receive, 8);
    }
}
