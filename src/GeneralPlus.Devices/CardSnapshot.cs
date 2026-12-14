// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// An inserted card's contents taken at one machine boundary, waiting to be
/// stored. <paramref name="Sequence"/> orders snapshots: one older than the
/// library last stored is not written.
/// </summary>
public sealed record CardSnapshot(string Hash, string Name, byte[] Image, long Sequence);
