// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::session_state and rtc_snapshot in src/machine.cpp.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

public sealed partial class SpiFlash
{
    internal void ArchiveCommand(SessionArchive archive)
    {
        _command = archive.U8(_command);
        _position = archive.U32(_position);
        _address = archive.U32(_address);
        _writeEnabled = archive.Boolean(_writeEnabled);
        _status = archive.U8(_status);
        _configuration = archive.U8(_configuration);
    }

    /// <summary>Take over another chip's command in progress, as when the same card is inserted again after a restore.</summary>
    internal void CopyCommandState(SpiFlash source)
    {
        _command = source._command;
        _position = source._position;
        _address = source._address & AddressMask;
        _writeEnabled = source._writeEnabled;
        _status = source._status;
        _configuration = source._configuration;
    }

    internal void LoadPersistentImage(ReadOnlySpan<byte> image)
    {
        if (image.Length != _data.Length)
        {
            throw new InvalidDataException("Flash save length does not match the loaded image.");
        }
        image.CopyTo(_data);
        ContentsChanged?.Invoke(0, _data.Length);
    }

    internal void MarkSaved()
    {
        Dirty = false;
    }
}
