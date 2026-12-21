// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B
{
    private const int PortCount = 4;
    private const int SerialPort = 3;

    /// <inheritdoc/>
    public ushort[] Buttons { get; } = new ushort[PortCount];

    /// <summary>
    /// Board callback receiving port D's latch and direction whenever either is
    /// written and returning the pin levels; null leaves the inputs at <see cref="Buttons"/>.
    /// </summary>
    public Func<ushort, ushort, ushort>? PortD { get; set; }

    /// <inheritdoc/>
    public void SetButton(int button, bool down, int port, int firstBit)
    {
        if ((uint)port >= Buttons.Length || (uint)button >= 16 || (uint)firstBit >= 16 || button + firstBit >= 16)
        {
            return;
        }
        int mask = 1 << (button + firstBit);
        Buttons[port] = (ushort)(down ? Buttons[port] & ~mask : Buttons[port] | mask);
    }

    /// <summary>
    /// Ports A-D, eight registers each from 0x7860: data, buffer, direction and
    /// others. Data reads sample the pins; buffer reads return the programmed
    /// latch, which data and buffer writes both set.
    /// </summary>
    private void MapGpioRegisters(RegisterMap map)
    {
        for (uint port = 0; port < PortCount; port++)
        {
            uint data = 0x7860 + port * 8;
            map.MapRead(data, ReadGpioData);
            map.MapWrite(data, (address, _, value) =>
            {
                _memory[address + 1] = value;
                UpdatePort(address);
            });
            map.MapWrite(data + 1, data + 2, (address, _, _) => UpdatePort(address & ~7u));
        }
    }

    private ushort ReadGpioData(uint address)
    {
        int port = (int)(address - 0x7860) / 8;
        ushort latch = _memory[address + 1];
        ushort direction = _memory[address + 2];
        return (ushort)((latch & direction) | (Buttons[port] & ~direction));
    }

    /// <summary>Port D's external device sees every latch and direction change and drives its input pins.</summary>
    private void UpdatePort(uint data)
    {
        if (data == 0x7860 + SerialPort * 8 && PortD is { } device)
        {
            Buttons[SerialPort] = device(_memory[data + 1], _memory[data + 2]);
        }
    }
}
