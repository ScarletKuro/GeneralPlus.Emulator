// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

/// <summary>A complete ROM file, as supplied, with its fingerprint, which takes long enough on a large ROM to make only once.</summary>
public sealed class RomImage
{
    private RomFingerprint? _fingerprint;

    /// <summary>Takes a ROM file's contents; the fingerprint is made when first asked for.</summary>
    public RomImage(byte[] contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        Contents = contents;
    }

    /// <summary>Takes a ROM file's contents with the fingerprint already made elsewhere.</summary>
    public RomImage(byte[] contents, RomFingerprint fingerprint) : this(contents)
    {
        _fingerprint = fingerprint;
    }

    /// <summary>The file's bytes, before any decoding; not to be changed.</summary>
    public byte[] Contents { get; }

    /// <summary>The hashes of <see cref="Contents"/>.</summary>
    public RomFingerprint Fingerprint => _fingerprint ??= RomFingerprint.Of(Contents);
}
