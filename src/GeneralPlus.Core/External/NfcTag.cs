// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.External;

/// <summary>
/// An NTAG21x-style ISO 14443-3 type A tag: a 7-byte UID, 4-byte pages and a password that
/// guards the pages from <see cref="FirstProtectedPage"/> on. Frames exclude their CRC.
/// </summary>
public sealed class NfcTag
{
    /// <summary>Bytes in a page.</summary>
    public const int PageSize = 4;

    /// <summary>Bytes in the UID.</summary>
    public const int UidSize = 7;

    private const byte CascadeTag = 0x88;
    private const byte Acknowledge = 0x0a;
    private readonly byte[] _uid;
    private readonly byte[] _pages;
    private readonly byte[] _password;
    private readonly byte[] _passwordAnswer;
    private State _state;
    private bool _authenticated;

    /// <summary>Creates a tag.</summary>
    /// <param name="uid">The seven bytes that identify the tag.</param>
    /// <param name="pages">All pages, from page 0.</param>
    /// <param name="password">The four bytes that open the protected pages.</param>
    /// <param name="passwordAnswer">The two bytes that answer the right password.</param>
    /// <param name="firstProtectedPage">First page that needs the password.</param>
    public NfcTag(ReadOnlySpan<byte> uid, ReadOnlySpan<byte> pages, ReadOnlySpan<byte> password,
        ReadOnlySpan<byte> passwordAnswer, int firstProtectedPage)
    {
        if (uid.Length != UidSize || pages.IsEmpty || pages.Length % PageSize != 0 || pages.Length > 256 * PageSize
            || password.Length != 4 || passwordAnswer.Length != 2)
        {
            throw new ArgumentException("A tag needs a 7-byte UID, whole pages, a 4-byte password and a 2-byte answer.");
        }
        _uid = uid.ToArray();
        _pages = pages.ToArray();
        _password = password.ToArray();
        _passwordAnswer = passwordAnswer.ToArray();
        FirstProtectedPage = firstProtectedPage;
    }

    private enum State
    {
        Idle,
        Ready1,
        Ready2,
        Active,
        Halted
    }

    /// <summary>First page that needs the password.</summary>
    public int FirstProtectedPage { get; }

    /// <summary>The reader's field went away: the tag forgets its state.</summary>
    public void LeaveField()
    {
        _state = State.Idle;
        _authenticated = false;
    }

    /// <summary>Answers a frame, or stays silent with an empty array.</summary>
    /// <param name="frame">The frame sent by the reader, without a CRC.</param>
    /// <param name="shortFrame">Whether it was a 7-bit frame.</param>
    public byte[] Answer(ReadOnlySpan<byte> frame, bool shortFrame)
    {
        if (frame.IsEmpty)
        {
            return [];
        }
        if (shortFrame)
        {
            // REQA wakes an idle tag, WUPA a halted one too.
            bool wakes = frame[0] == 0x52 || (frame[0] == 0x26 && _state != State.Halted);
            _authenticated = false;
            _state = wakes ? State.Ready1 : _state;
            return wakes ? [0x44, 0x00] : [];
        }
        byte[]? answer = _state switch
        {
            State.Ready1 => Select(frame, 0x93, [CascadeTag, .. _uid.AsSpan(0, 3)], 0x04, State.Ready2),
            State.Ready2 => Select(frame, 0x95, _uid.AsSpan(3), 0x00, State.Active),
            State.Active => Execute(frame),
            _ => null
        };
        if (answer is null)
        {
            _authenticated = false;
            _state = _state == State.Halted ? State.Halted : State.Idle;
        }
        return answer ?? [];
    }

    private byte[]? Select(ReadOnlySpan<byte> frame, byte cascade, ReadOnlySpan<byte> part, byte acknowledge, State next)
    {
        if (frame.Length < 2 || frame[0] != cascade)
        {
            return null;
        }
        byte check = (byte)(part[0] ^ part[1] ^ part[2] ^ part[3]);
        if (frame[1] == 0x20)
        {
            return [.. part, check];
        }
        if (frame[1] != 0x70 || frame.Length != 7 || !frame.Slice(2, 4).SequenceEqual(part) || frame[6] != check)
        {
            return null;
        }
        _state = next;
        return [acknowledge];
    }

    private byte[]? Execute(ReadOnlySpan<byte> frame)
    {
        switch (frame[0])
        {
            case 0x30 when frame.Length == 2 && Readable(frame[1]):
                var data = new byte[4 * PageSize];
                for (int index = 0; index < data.Length; index++)
                {
                    // A read past the last page wraps round to page 0.
                    data[index] = _pages[((frame[1] * PageSize) + index) % _pages.Length];
                }
                return data;
            case 0x1b when frame.Length == 5 && frame[1..].SequenceEqual(_password):
                _authenticated = true;
                return [.. _passwordAnswer];
            case 0xa2 when frame.Length == 6 && frame[1] >= 4 && frame[1] < _pages.Length / PageSize && Readable(frame[1]):
                frame[2..].CopyTo(_pages.AsSpan(frame[1] * PageSize));
                return [Acknowledge];
            case 0x50:
                _state = State.Halted;
                _authenticated = false;
                return [];
            default:
                return null;
        }
    }

    private bool Readable(int page)
    {
        return page < _pages.Length / PageSize && (_authenticated || page < FirstProtectedPage);
    }
}
