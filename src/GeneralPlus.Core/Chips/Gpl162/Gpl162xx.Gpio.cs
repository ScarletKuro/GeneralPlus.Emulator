// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private const int PortCount = 4;

    /// <inheritdoc/>
    public ushort[] Buttons { get; } = new ushort[PortCount];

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
        for (int port = 0; port < PortCount; port++)
        {
            uint data = (uint)PortData(port);
            map.MapRead(data, ReadGpioData);
            map.MapWrite(data, (address, _, value) =>
            {
                _memory[address + 1] = value;
                UpdatePort(address);
            });
            map.MapWrite(data + 1, data + 3, (address, _, _) => UpdatePort(address & ~7u));
        }
    }

    private static int PortData(int port) => 0x7860 + (port * 8);

    /// <inheritdoc/>
    public ushort ReadPins(int port) => ReadGpioData((uint)PortData(port));

    private ushort ReadGpioData(uint address)
    {
        int port = (int)(address - 0x7860) / 8;
        ushort latch = _memory[address + 1];
        ushort direction = _memory[address + 2];
        int levels = (latch & direction) | (ExternalLevels(port) & ~direction);
        if (_challenge is { Drives: true } && port == _challengeData.Port)
        {
            levels = WithLevel(levels, 1 << _challengeData.Bit, _challenge.Output);
        }
        return (ushort)levels;
    }

    /// <summary>
    /// Whether an address is the data of a port whose pins change only at peripheral edges and
    /// register writes. An oscillator and an infrared receiver change with the time instead.
    /// </summary>
    private bool IsSteadyPortData(uint address)
    {
        int port = (int)(address - 0x7860) / 8;
        return (uint)port < PortCount && address == PortData(port)
            && (_blinkerStops.Length == 0 || port != _blinkerOutput.Port)
            && (!_hasInfrared || port != _infraredReceiver.Port);
    }

    private void UpdatePort(uint data)
    {
        if (data == PortData(_eepromPort))
        {
            UpdateEeprom();
        }
        UpdateBlinker();
        UpdateRomBank();
        UpdateRomBlocks();
        UpdateChallengeChip();
        UpdateInfraredLed();
        UpdateSpiSelect();
    }
}
