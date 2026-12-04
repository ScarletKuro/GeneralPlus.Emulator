// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Debug;

/// <summary>The capture result: the written PNG and its size.</summary>
public sealed record DebugCapture(string Path, int PixelWidth, int PixelHeight);
