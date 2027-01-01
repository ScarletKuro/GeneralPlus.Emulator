// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>A mono Microsoft ADPCM sound in a RIFF WAVE file inside a flash image, decoded sample by sample.</summary>
internal sealed class AdpcmWave(ReadOnlyMemory<byte> flash)
{
    private const int AdpcmFormat = 2;
    // Predictor, step size and two samples start every block.
    private const int BlockHeader = 7;
    private const int SmallestStep = 16;
    private const int ChunkHeader = 8;

    private readonly ReadOnlyMemory<byte> _flash = flash;
    private int _position;
    private int _remaining;
    private int _blockSize;
    private int _blockRemaining;
    private int _predictor;
    private int _step;
    private int _last;
    private int _previous;
    // Header samples still to be played, and whether the low half of the current byte is next.
    private int _headerSamples;
    private bool _lowHalf;

    // The tables of the format itself.
    private static ReadOnlySpan<int> StepFactors => [230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230];

    private static ReadOnlySpan<int> FirstCoefficients => [256, 512, 0, 192, 240, 460, 392];

    private static ReadOnlySpan<int> SecondCoefficients => [0, -256, 0, 64, 0, -208, -232];

    /// <summary>Whether every sample has been played.</summary>
    public bool Finished => _headerSamples == 0 && _remaining == 0;

    /// <summary>The samples of a sound that has just been started.</summary>
    public int CountSamples()
    {
        if (_blockSize <= BlockHeader)
        {
            return 0;
        }
        // Every block has two samples in its header and two in each byte after it.
        int bytes = _remaining + (_headerSamples != 0 ? BlockHeader : 0);
        int last = bytes % _blockSize;
        int blocks = bytes / _blockSize * (_blockSize - BlockHeader + 1);
        return 2 * (blocks + (last >= BlockHeader ? last - BlockHeader + 1 : 0));
    }

    /// <summary>Starts the file at a byte of the flash; anything but a mono sound in this format is silent.</summary>
    public void Start(long address)
    {
        Stop();
        ReadOnlySpan<byte> image = _flash.Span;
        if (address < 0 || address > image.Length - 12)
        {
            return;
        }
        int position = (int)address;
        if (!image[position..].StartsWith("RIFF"u8) || !image[(position + 8)..].StartsWith("WAVE"u8))
        {
            return;
        }
        position += 12;
        while (position <= image.Length - ChunkHeader)
        {
            ReadOnlySpan<byte> name = image.Slice(position, 4);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(image[(position + 4)..]);
            position += ChunkHeader;
            if (size > image.Length - position)
            {
                return;
            }
            ReadOnlySpan<byte> chunk = image.Slice(position, (int)size);
            if (name.SequenceEqual("fmt "u8))
            {
                if (chunk.Length < 14 || BinaryPrimitives.ReadUInt16LittleEndian(chunk) != AdpcmFormat
                    || BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]) != 1)
                {
                    return;
                }
                _blockSize = BinaryPrimitives.ReadUInt16LittleEndian(chunk[12..]);
            }
            else if (name.SequenceEqual("data"u8))
            {
                _position = position;
                _remaining = _blockSize > BlockHeader ? chunk.Length : 0;
                StartBlock();
                return;
            }
            position += (int)(size + (size & 1));
        }
    }

    /// <summary>Forgets the sound.</summary>
    public void Stop()
    {
        _position = 0;
        _remaining = 0;
        _blockSize = 0;
        _blockRemaining = 0;
        _predictor = 0;
        _step = 0;
        _last = 0;
        _previous = 0;
        _headerSamples = 0;
        _lowHalf = false;
    }

    /// <summary>The next sample; silence after the last.</summary>
    public short Next()
    {
        if (_headerSamples != 0)
        {
            // The older of the two comes first.
            _headerSamples--;
            return (short)(_headerSamples == 1 ? _previous : _last);
        }
        if (_remaining == 0)
        {
            return 0;
        }
        int value = _flash.Span[_position];
        int nibble = _lowHalf ? value & 15 : value >> 4;
        if (_lowHalf)
        {
            _position++;
            _remaining--;
            _blockRemaining--;
        }
        _lowHalf = !_lowHalf;
        int difference = nibble >= 8 ? nibble - 16 : nibble;
        int predicted = ((_last * FirstCoefficients[_predictor]) + (_previous * SecondCoefficients[_predictor])) >> 8;
        int sample = Math.Clamp(predicted + (difference * _step), short.MinValue, short.MaxValue);
        _previous = _last;
        _last = sample;
        _step = Math.Clamp((_step * StepFactors[nibble]) >> 8, SmallestStep, short.MaxValue);
        if (_blockRemaining == 0)
        {
            StartBlock();
        }
        return (short)sample;
    }

    private void StartBlock()
    {
        ReadOnlySpan<byte> image = _flash.Span;
        if (_remaining < BlockHeader)
        {
            _remaining = 0;
            return;
        }
        ReadOnlySpan<byte> header = image.Slice(_position, BlockHeader);
        _predictor = Math.Min((int)header[0], FirstCoefficients.Length - 1);
        _step = BinaryPrimitives.ReadInt16LittleEndian(header[1..]);
        _last = BinaryPrimitives.ReadInt16LittleEndian(header[3..]);
        _previous = BinaryPrimitives.ReadInt16LittleEndian(header[5..]);
        _headerSamples = 2;
        _lowHalf = false;
        _blockRemaining = Math.Min(_blockSize, _remaining) - BlockHeader;
        _position += BlockHeader;
        _remaining -= BlockHeader;
    }

    public void Archive(SessionArchive archive)
    {
        _position = archive.I32(_position);
        _remaining = archive.I32(_remaining);
        _blockSize = archive.I32(_blockSize);
        _blockRemaining = archive.I32(_blockRemaining);
        _predictor = archive.I32(_predictor);
        _step = archive.I32(_step);
        _last = archive.I32(_last);
        _previous = archive.I32(_previous);
        _headerSamples = archive.I32(_headerSamples);
        _lowHalf = archive.Boolean(_lowHalf);
        if (_position < 0 || _remaining < 0 || _position > _flash.Length - _remaining || _blockSize is < 0 or > ushort.MaxValue
            || _blockRemaining < 0 || _blockRemaining > _remaining || (_remaining != 0 && _blockRemaining == 0)
            || _predictor < 0 || _predictor >= FirstCoefficients.Length || _headerSamples is < 0 or > 2
            || _last != (short)_last || _previous != (short)_previous || _step != (short)_step)
        {
            throw new InvalidDataException("Invalid voice state.");
        }
    }
}
