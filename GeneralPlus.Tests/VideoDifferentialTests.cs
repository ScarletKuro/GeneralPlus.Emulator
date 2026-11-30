// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Video;

static class VideoDifferentialTests
{
    public static void Run(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadUInt32() != 0x56475031)
        {
            throw new InvalidDataException("Unrecognized video fixture format.");
        }

        var flash = new byte[SpiFlash.Capacity];
        for (int i = 0; i < flash.Length; i++)
        {
            flash[i] = (byte)((i * 73) ^ (i >> 9));
        }

        var machine = new Gpl951xx(flashImage: flash);
        var colors = new ushort[0x8000];
        var converted = new uint[0x8000];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = (ushort)i;
        }

        int scenes = 0;
        int tables = 0;
        long pixels = 0;
        while (true)
        {
            uint operation = reader.ReadUInt32();
            if (operation == 0)
            {
                break;
            }
            if (operation == 1)
            {
                int mode = (int)reader.ReadUInt32();
                uint flags = reader.ReadUInt32();
                uint scanline = reader.ReadUInt32();
                uint chipBase = reader.ReadUInt32();
                ushort saturation = (ushort)reader.ReadUInt32();
                bool reset = reader.ReadUInt32() != 0;
                Load(reader, machine.Bus.Memory);
                Load(reader, machine.Bus.Palette.AsSpan(0, 1024));
                Load(reader, machine.Bus.Sprites);
                if (reset)
                {
                    machine.Video.Reset();
                }

                machine.Video.SetSaturation(saturation);
                machine.Video.ChipSelectBase = chipBase;
                int length;
                if (mode == 0)
                {
                    machine.Render();
                    length = machine.Pixels.Length;
                }
                else
                {
                    RenderRow(machine, mode, flags, scanline);
                    length = 128;
                }

                for (int i = 0; i < length; i++)
                {
                    uint expected = reader.ReadUInt32();
                    if (expected != machine.Pixels[i])
                    {
                        throw new Exception($"Video divergence: scene={scenes}, mode={mode}, pixel={i}, "
                            + $"C++={expected:x8}, C#={machine.Pixels[i]:x8}.");
                    }
                }

                scenes++;
                pixels += length;
            }
            else if (operation == 2)
            {
                ushort saturation = (ushort)reader.ReadUInt32();
                ushort fade = (ushort)reader.ReadUInt32();
                machine.Video.SetSaturation(saturation);
                machine.Video.SetFade(fade);
                machine.Video.ConvertColors(colors, converted);
                for (int i = 0; i < converted.Length; i++)
                {
                    uint expected = reader.ReadUInt32();
                    if (expected != converted[i])
                    {
                        throw new Exception($"Color divergence: saturation={saturation:x4}, fade={fade:x4}, "
                            + $"RGB555={i:x4}, C++={expected:x8}, C#={converted[i]:x8}.");
                    }
                }

                tables++;
            }
            else
            {
                throw new InvalidDataException($"Unknown video fixture operation {operation}.");
            }
        }

        if (reader.BaseStream.Position != reader.BaseStream.Length || scenes == 0 || tables != 281)
        {
            throw new InvalidDataException("Incomplete video fixture or trailing data.");
        }

        Console.WriteLine($"PASS: {scenes} C++ render scenes/scanlines ({pixels} pixels), "
            + $"plus {tables} complete RGB555 tables ({tables * 32768} colors).");
    }

    private static void Load(BinaryReader reader, Span<ushort> destination)
    {
        for (int i = 0; i < destination.Length; i++)
        {
            destination[i] = (ushort)reader.ReadUInt32();
        }
    }

    private static void RenderRow(Gpl951xx machine, int mode, uint flags, uint scanline)
    {
        ushort[] memory = machine.Bus.Memory;
        VideoRenderer video = machine.Video;
        video.SetCompressionIncrement(memory[0x701c]);
        video.SetCompressionStart(memory[0x701d]);
        video.SetCompressionStep(memory[0x701e]);
        video.SetBlendControl(memory[0x702a]);
        video.SetFade(memory[0x7030]);
        video.SetSpriteControl(memory[0x7042]);
        video.SetVideoControl(memory[0x707f]);
        video.BeginLine(ClipRectangle.Handheld);
        for (int priority = 0; priority < 4; priority++)
        {
            if (mode == 1)
            {
                video.DrawPage((flags & 1) != 0, ClipRectangle.Handheld, scanline, priority,
                    memory[0x702b], memory[0x7020], memory.AsSpan(0x7010), memory.AsSpan(0x7012),
                    machine.Bus.Palette, memory.AsSpan(0x7100));
            }
            else
            {
                video.DrawSprites((flags & 1) != 0, (flags & 4) != 0 ? 2 : 1,
                    memory[0x703a], (flags & 2) != 0, ClipRectangle.Handheld, scanline,
                    priority, 0x10000, machine.Bus.Palette, machine.Bus.Sprites);
            }
        }

        video.ApplyPalette(machine.Pixels.AsSpan(0, 128), ClipRectangle.Handheld);
    }
}
