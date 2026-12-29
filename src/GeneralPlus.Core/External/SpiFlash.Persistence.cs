// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::session_state and rtc_snapshot in src/machine.cpp.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

public sealed partial class SpiFlash
{
    // A boot flash shares its image with the program. Checkpoint only changed sectors,
    // including when restoring an earlier save over a machine that has since programmed it.
    internal void ArchiveChanges(SessionArchive archive, ReadOnlySpan<byte> original)
    {
        const int sector = 4096;
        if (archive.Reading)
        {
            original.CopyTo(_data);
            Dirty = false;
        }
        for (int start = 0; start < _data.Length; start += sector)
        {
            Span<byte> bytes = _data.AsSpan(start, sector);
            if (archive.Boolean(Dirty && !archive.Reading && !bytes.SequenceEqual(original.Slice(start, sector))))
            {
                for (int i = 0; i < bytes.Length; i++)
                {
                    bytes[i] = archive.U8(bytes[i]);
                }
                Dirty = true;
            }
        }
    }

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
}
