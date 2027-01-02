// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>A newly opened session with the selected board configured and no host time applied.</summary>
public sealed class DeviceSession
{
    private readonly ICartridgeSession _session;
    private readonly SpiSession? _spi;

    /// <summary>Selected once at open. Hosts dispatch once per frame.</summary>
    public IMachine Machine => _session.Machine;

    /// <summary>Access to SPI-specific storage and diagnostics.</summary>
    public SpiSession SpiSession => _spi
        ?? throw new NotSupportedException("This operation requires a GPL951xx SPI cartridge.");

    /// <summary>Why an existing checkpoint was rejected.</summary>
    public string? LastRestoreError => _session.LastRestoreError;

    /// <summary>Elapsed host time recorded by a board with an RTC.</summary>
    public ulong? OfflineSeconds(long now) => _spi?.OfflineSeconds(now);

    /// <summary>Advance the RTC on equipped boards.</summary>
    public void AdvanceRtcSeconds(ulong seconds) => _spi?.Machine.AdvanceRtcSeconds(seconds);

    /// <summary>Install the host compiler only for immutable executable mappings.</summary>
    public void SetCompiler(BlockCompiler? compiler)
    {
        if (_spi is not null)
        {
            _spi.Machine.Cpu.BlockCompiler = compiler;
        }
    }

    /// <summary>Copy persistent storage and the running machine, to encode as a save while the game runs on.</summary>
    public SaveCapture CaptureSave(long? now) => _session.CaptureSave(now);

    /// <summary>Capture and encode persistent storage and the running machine for the host at once.</summary>
    public byte[] CreateSaveContainer(long? now) => _session.CreateSaveContainer(now);

    /// <summary>The wiring selected from the original cartridge image.</summary>
    public HandheldControls Controls { get; }

    /// <summary>Whether the machine resumed the saved running state.</summary>
    public bool Resumed { get; }

    /// <summary>Whether no profile lists the ROM and none was chosen, so that it runs on the default board; only from <see cref="OpenFile"/>.</summary>
    public bool OnDefaultBoard { get; private set; }

    /// <summary>Live rewiring can only change controls for the same chip and storage bus.</summary>
    public void ValidateProfile(HandheldControls next)
    {
        if (!Controls.CanSwitchTo(next))
        {
            throw new InvalidOperationException("This profile is for different hardware. Open a matching cartridge instead.");
        }
    }

    /// <summary>Identify a file-backed cartridge before opening its optional boot ROM and save.</summary>
    public static DeviceSession OpenFile(DeviceProfileCatalog catalog, string profile, string gamePath,
        string? bootPath, string? savePath, CheckpointPolicy policy = CheckpointPolicy.ResumeIfCompatible)
    {
        if (policy == CheckpointPolicy.RequireResume && !File.Exists(savePath))
        {
            throw new FileNotFoundException("Initial save does not exist.", savePath);
        }
        var cartridge = new CartridgeFile(gamePath);
        HandheldControls controls = catalog.ResolveOrDefault(cartridge.Image, profile, bootPath is not null);
        RequireBootable(cartridge.Image, controls, bootPath is not null);
        DeviceSession session = controls.Family switch
        {
            ChipFamily.Gpl162xx => new DeviceSession(controls, policy, Wire(Gpl162xxSession.OpenFile(cartridge, controls.Cartridge, controls.Definition.Eeprom?.NewContents(), savePath, controls.Definition.ExternalRam), controls)),
            ChipFamily.Gpl951xx => new DeviceSession(controls, policy, WithoutDumpedSave(SpiSession.LoadFile(cartridge, bootPath, savePath), cartridge.Image, controls)),
            _ => throw new NotSupportedException($"No machine for {controls.Family}.")
        };
        session.OnDefaultBoard = profile.Equals("auto", StringComparison.OrdinalIgnoreCase)
            && !controls.Definition.RomSha1.Contains(cartridge.Image.Fingerprint.Sha1, StringComparer.OrdinalIgnoreCase);
        return session;
    }

    /// <summary>
    /// Open a previously identified in-memory cartridge, through <paramref name="bootRom"/>
    /// when there is one and in independent boot mode otherwise.
    /// </summary>
    public static DeviceSession Open(RomImage game, HandheldControls controls, byte[]? save,
        CheckpointPolicy policy = CheckpointPolicy.ResumeIfCompatible, byte[]? bootRom = null)
    {
        RequireBootable(game, controls, bootRom is not null);
        return controls.Family switch
        {
            ChipFamily.Gpl162xx => new DeviceSession(controls, policy, Wire(new Gpl162xxSession(game, controls.Cartridge, controls.Definition.Eeprom?.NewContents(), save, controls.Definition.ExternalRam), controls)),
            ChipFamily.Gpl951xx => new DeviceSession(controls, policy, WithoutDumpedSave(
                bootRom is null ? SpiSession.LoadIndependent(game, save) : SpiSession.Load(bootRom, game, save), game, controls)),
            _ => throw new NotSupportedException($"No machine for {controls.Family}.")
        };
    }

    /// <summary>Whether the board takes this image, by its boot header, and can start it.</summary>
    private static void RequireBootable(RomImage game, HandheldControls controls, bool hasBootRom)
    {
        CartridgeHeader? detected = CartridgeFile.DetectHeader(game.Contents);
        if (hasBootRom && (detected is { Family: not ChipFamily.Gpl951xx } || controls.Family != ChipFamily.Gpl951xx))
        {
            throw new InvalidDataException("Only GPL951xx cartridges start from the reference boot ROM. Omit it for this one.");
        }
        // Parallel ROMs have no header, and the reference BIOS boots GPL951xx images without one.
        if (detected is null && controls.Family == ChipFamily.Gpl951xx && !hasBootRom)
        {
            throw new NotSupportedException("Expected GP-SPIF-HEADER, a GPL162xx serial flash or NAND boot header or a ROM with valid vectors. Headerless GPL951xx images require a reference BIOS.");
        }
        if (detected is { } header && !controls.Takes(header))
        {
            throw new InvalidDataException($"Profile '{controls.Id}' does not match the cartridge format.");
        }
    }

    private static Gpl162xxSession Wire(Gpl162xxSession session, HandheldControls controls)
    {
        if (controls.Definition.Eeprom is { } wiring && session.Eeprom is { } eeprom)
        {
            session.Machine.ConnectEeprom(eeprom, wiring.Port[0] - 'A', wiring.Clock, wiring.Data);
        }
        if (controls.Definition.RomBankPins is { Length: > 0 } bankPins && session.Machine.RomBankCount > 1)
        {
            session.Machine.ConnectRomBanks([.. bankPins.Select(pin => pin.Pin)]);
        }
        if (controls.Definition.SwappedRomAddressLines is [int first, int second])
        {
            session.Machine.SwapRomAddressLines(first, second);
        }
        if (controls.Definition.InternalRom)
        {
            session.Machine.ShowInternalRom();
        }
        if (controls.Definition.RomAddressPins)
        {
            session.Machine.ConnectRomAddressPins();
        }
        if (controls.Definition.MotionSelect is { } select)
        {
            session.Machine.ConnectMotionSensor(new Bma150(), select.Pin);
        }
        if (controls.Definition.ChallengeChip is { } challenge)
        {
            session.Machine.ConnectChallengeChip(challenge.Data.Pin, challenge.Clock.Pin, challenge.Mode[0].Pin, challenge.Mode[1].Pin);
        }
        if (controls.Definition.CounterChip is { } counter)
        {
            session.Machine.ConnectCounterChip(counter.Data.Pin, counter.Clock.Pin, counter.Ready.Pin);
        }
        if (controls.Definition.Display.ExternalLcd)
        {
            session.Machine.ConnectLcd();
        }
        if (controls.Definition.Blinker is { } blinker)
        {
            session.Machine.ConnectBlinker(blinker.Output.Pin, blinker.HalfPeriod, [.. blinker.Stops.Select(pin => pin.Pin)]);
        }
        if (controls.Definition.Link?.Infrared is { } infrared)
        {
            session.Machine.ConnectInfrared(infrared.Led.Pin, infrared.Receiver.Pin);
        }
        return session;
    }

    /// <summary>
    /// Clears the save an image was dumped with, unless the player already has one. Only the
    /// images the profile names hold one there, not others opened with the same controls.
    /// </summary>
    private static SpiSession WithoutDumpedSave(SpiSession session, RomImage game, HandheldControls controls)
    {
        if (controls.Definition.DumpedSave is { } dumped && !session.HasSave && controls.Definition.HoldsDumpedSave(game))
        {
            session.EraseFlash(dumped.Offset, dumped.Length);
        }
        return session;
    }

    private DeviceSession(HandheldControls controls, CheckpointPolicy policy, ICartridgeSession session)
    {
        Controls = controls;
        _session = session;
        _spi = session as SpiSession;
        Resumed = policy != CheckpointPolicy.ColdBoot && Restore(policy);
        if (!Resumed)
        {
            // Start from the saved storage, also where the checkpoint is of a different board.
            Machine.Reset();
        }
        controls.ConfigureHardware(Machine);
    }

    private bool Restore(CheckpointPolicy policy)
    {
        if (!_session.RestoreSession())
        {
            if (policy != CheckpointPolicy.ResumeIfCompatible && LastRestoreError is string error)
            {
                throw new InvalidDataException($"Initial checkpoint cannot be restored: {error}");
            }
            if (policy == CheckpointPolicy.RequireResume)
            {
                throw new InvalidDataException("The save has no resumable session.");
            }
            return false;
        }
        if (Controls.Definition.MatchesCheckpointHardware(Machine))
        {
            return true;
        }
        if (policy != CheckpointPolicy.ResumeIfCompatible)
        {
            throw new InvalidDataException("Initial checkpoint uses different device hardware.");
        }
        // A different board needs firmware initialization. Its saved storage and clock are kept.
        return false;
    }
}
