// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics;

/// <summary>A moment of a session to return to with <see cref="DiagnosticSession.Reopen"/>, kept in memory.</summary>
public sealed class SessionBookmark
{
    private readonly byte[] _checkpoint;
    private readonly InputSnapshot _inputs;
    private readonly ushort[] _levels;
    private readonly ushort[]? _defaults;
    private readonly short _microphone;
    private readonly (byte[] Contents, string Hash, string Name)? _card;

    internal SessionBookmark(DeviceSession device, DeviceInputs inputs)
    {
        IMachine machine = device.Machine;
        // Without a host time, so that returning adds no time away.
        Save = device.CreateSaveContainer(null);
        _checkpoint = machine.CreateCheckpoint();
        Frame = machine.Frames;
        ProgramCounter = machine.Cpu.ProgramCounter;
        _inputs = inputs.Capture();
        _levels = [.. machine.Buttons];
        _defaults = (machine as Gpl951xx)?.InputDefaults.ToArray();
        _microphone = machine is IAccessoryMachine accessories ? accessories.MicrophoneSample : (short)0;
        // A save names the inserted card without holding what the game wrote to it.
        _card = machine is Gpl951xx { RemovableFlash: { } card } board
            ? (card.Data.ToArray(), board.RemovableFlashHash, board.RemovableFlashName)
            : null;
    }

    /// <summary>The frame it was made in.</summary>
    public ulong Frame { get; }

    /// <summary>The instruction that ran next.</summary>
    public uint ProgramCounter { get; }

    internal byte[] Save { get; }

    /// <summary>
    /// Puts a reopened machine at this moment exactly: opening it released every input, which can wake a
    /// sleeping device, and no save records what is held.
    /// </summary>
    /// <param name="machine">The machine of the reopened session.</param>
    /// <returns>The machine's inputs, held and moving as they were.</returns>
    /// <exception cref="InvalidDataException">The machine is not of a session reopened from this bookmark.</exception>
    public DeviceInputs Resume(IMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        if (!machine.TryRestoreCheckpoint(_checkpoint, out string? error))
        {
            throw new InvalidDataException(error);
        }
        InsertCard(machine);
        if (machine is Gpl951xx board && _defaults is not null)
        {
            board.SetInputDefaults(_defaults);
        }
        _levels.CopyTo(machine.Buttons, 0);
        if (machine is IAccessoryMachine accessories)
        {
            accessories.MicrophoneSample = _microphone;
        }
        return _inputs.Resume(machine);
    }

    internal void InsertCard(IMachine machine)
    {
        if (_card is { } card && machine is Gpl951xx board)
        {
            board.InsertRemovableFlash(card.Contents, card.Hash, card.Name);
        }
    }
}
