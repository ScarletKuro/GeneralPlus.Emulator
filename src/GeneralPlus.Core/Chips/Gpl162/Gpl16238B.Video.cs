// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B
{
    private readonly ushort[] _palette = new ushort[4096];
    private readonly ushort[] _sprites = new ushort[4096];

    private uint PaletteIndex(uint address) => ((_memory[0x703a] & 12u) << 6) + address - 0x7300;
    private uint SpriteIndex(uint address) => ((_memory[0x707e] & 3u) << 10) + address - 0x7400;

    private void CopySprites(ushort count)
    {
        uint source = _memory[0x7070];
        uint destination = _memory[0x7071] & 0x3ffu;
        for (uint i = 0; i <= (count & 0x3ff) && destination + i < 0x400; i++)
        {
            _sprites[SpriteIndex(0x7400 + destination + i)] = Read(source + i);
        }
        _memory[0x7072] = 0;
    }

    /// <summary>Renders the current PPU state to an ARGB buffer for inspection.</summary>
    public void Render(Span<uint> pixels, int width, int height)
    {
        var video = new VideoRenderer(address => _memory[address & 0x3fffff]);
        video.Render(_memory, _palette, _sprites, pixels, width, height, extendedPages: true);
    }
}
