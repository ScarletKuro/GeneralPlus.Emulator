// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>Where the machine's picture is shown. The emulation thread calls it after each frame.</summary>
public interface IVideoOutput
{
    /// <summary>Show a picture of ARGB pixels, row by row; the span is valid only during the call.</summary>
    void Present(ReadOnlySpan<uint> pixels, int width, int height);
}
