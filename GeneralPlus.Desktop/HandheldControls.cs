// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

/// <summary>
/// Frontend wiring for physical handheld controls. Firmware determines GPIO direction
/// and reads pin levels; it cannot discover which keyboard key the host should connect.
/// This configuration never changes the core's instruction or peripheral behavior.
/// </summary>
internal sealed class HandheldControls
{
    public static HandheldControls Chiikawa { get; } = new("Chiikawa", 1, 1, 4);
    public static HandheldControls Punirunes { get; } = new("Punirunes", 5, 13, 3);
    public static HandheldControls MonsterBall { get; } = new("Monster Ball", 0, 0, 4);
    public static HandheldControls KenshiNoMichi { get; } = new("Kenshi no Michi", 5, 14, 3);

    public string Name { get; }
    public int Port { get; }
    public int FirstBit { get; }
    public int ButtonCount { get; }
    public bool HasFinger => this == Punirunes;

    private HandheldControls(string name, int port, int firstBit, int buttonCount)
    {
        Name = name;
        Port = port;
        FirstBit = firstBit;
        ButtonCount = buttonCount;
    }

    public static HandheldControls Resolve(ReadOnlySpan<byte> game, string selection = "auto")
    {
        if (selection == "punirunes")
        {
            return Punirunes;
        }
        if (selection == "chiikawa")
        {
            return Chiikawa;
        }
        if (selection == "monster-ball")
        {
            return MonsterBall;
        }
        if (selection == "kenshi-no-michi")
        {
            return KenshiNoMichi;
        }
        if (selection != "auto")
        {
            throw new ArgumentException("Controls must be auto, chiikawa, punirunes, monster-ball or kenshi-no-michi.", nameof(selection));
        }
        string hash = Convert.ToHexString(SHA1.HashData(game));
        return hash switch
        {
            "6244AFD57990B178B4C404D6A08735B6DB5348F8" => Punirunes,
            "A7F16AD7ABFC13C67D8E50F462882A771B6777AB" => MonsterBall,
            "5A1AA31127A188CDCE1EFB87D48016B49AEBFD61" => KenshiNoMichi,
            _ => Chiikawa
        };
    }

    public void SetButton(Gpl951xx machine, int button, bool down)
    {
        if (this == KenshiNoMichi && button >= 0 && button < 3)
        {
            if (button == 1)
            {
                machine.SetPowerKey(down);
                machine.SetButton(0, down, port: 5, firstBit: 14);
            }
            else
            {
                machine.SetButton(0, down, port: 0, firstBit: button == 0 ? 1 : 2);
            }
            return;
        }
        if (this == MonsterBall && button >= 0 && button < 4)
        {
            machine.SetButton(0, !down, port: 0, firstBit: button);
            return;
        }
        if (button >= 4 && button < 8)
        {
            SetDirection(machine, button - 4, down);
            return;
        }
        if (HasFinger && button == 3)
        {
            if (down)
            {
                machine.Buttons[1] |= 0x20;
            }
            else
            {
                machine.Buttons[1] &= 0xffdf;
            }
            return;
        }
        if (HasFinger && button >= 0 && button < 3)
        {
            int bit = button switch
            {
                0 => 14, // A: next/change value
                1 => 15, // B: confirm/power
                _ => 13  // C: back
            };
            machine.SetButton(0, down, Port, bit);
            return;
        }
        if (button >= 0 && button < ButtonCount)
        {
            machine.SetButton(button, down, Port, FirstBit);
        }
    }

    public void SetDirection(Gpl951xx machine, int direction, bool down)
    {
        if (HasFinger && direction >= 0 && direction < 4)
        {
            machine.SetButton(direction, down, port: 1, firstBit: 1);
        }
    }

    public void Release(Gpl951xx machine)
    {
        for (int button = 0; button < 4; button++)
        {
            SetButton(machine, button, false);
            SetDirection(machine, button, false);
        }
    }
}
