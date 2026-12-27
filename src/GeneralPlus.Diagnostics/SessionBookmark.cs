// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics;

/// <summary>A moment of a session to return to with <see cref="DiagnosticSession.Reopen"/>, kept in memory.</summary>
public sealed class SessionBookmark
{
    private readonly byte[] _checkpoint;
    private readonly ushort[] _levels;
    private readonly short _microphone;
    private readonly (byte[] Contents, string Hash, string Name)? _card;

    internal SessionBookmark(DeviceSession device)
    {
        IMachine machine = device.Machine;
        // Without a host time, so that returning adds no time away.
        Save = device.CreateSaveContainer(null);
        _checkpoint = machine.CreateCheckpoint();
        Frame = machine.Frames;
        ProgramCounter = machine.Cpu.ProgramCounter;
        _levels = [.. machine.Buttons];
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
    /// Undoes what creating <see cref="DeviceInputs"/> on the machine did, which releases every input and
    /// so can wake a sleeping device, and holds the inputs that were held, which no save records.
    /// </summary>
    /// <param name="machine">The machine of the reopened session.</param>
    /// <exception cref="InvalidDataException">The machine is not of a session reopened from this bookmark.</exception>
    public void Resume(IMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        if (!machine.TryRestoreCheckpoint(_checkpoint, out string? error))
        {
            throw new InvalidDataException(error);
        }
        InsertCard(machine);
        _levels.CopyTo(machine.Buttons, 0);
        if (machine is IAccessoryMachine accessories)
        {
            accessories.MicrophoneSample = _microphone;
        }
    }

    internal void InsertCard(IMachine machine)
    {
        if (_card is { } card && machine is Gpl951xx board)
        {
            board.InsertRemovableFlash(card.Contents, card.Hash, card.Name);
        }
    }
}
