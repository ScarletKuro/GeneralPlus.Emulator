// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

internal sealed record SaveContents(byte[] Flash, byte[] Rtc, byte[] Checkpoint, long? HostSeconds);
