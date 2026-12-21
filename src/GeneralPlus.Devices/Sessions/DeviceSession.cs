// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>A newly opened session with the selected board configured and no host time applied.</summary>
public sealed class DeviceSession
{
    private readonly SpiSession? _spi;
    private readonly NandSession? _nand;

    /// <summary>Selected once at open. Hosts dispatch once per frame.</summary>
    public IMachine Machine { get; }

    /// <summary>Access to SPI-specific diagnostics and checkpoints.</summary>
    public SpiSession SpiSession => _spi
        ?? throw new NotSupportedException("This operation requires a GPL951xx SPI cartridge.");

    /// <summary>Whether this board supports recording from a running checkpoint.</summary>
    public bool SupportsCheckpoints => _spi is not null;

    /// <summary>Why an existing checkpoint was rejected.</summary>
    public string? LastRestoreError => _spi?.LastRestoreError;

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

    /// <summary>Capture board-specific persistent storage for the host.</summary>
    public byte[] CreateSaveContainer(long now) => _nand?.Capture() ?? SpiSession.CreateSaveContainer(now);

    /// <summary>Save file-backed storage, including a checkpoint when supported.</summary>
    public void SaveSession(long now)
    {
        if (_nand is not null)
        {
            _nand.Save();
        }
        else
        {
            SpiSession.SaveSession(now);
        }
    }

    /// <summary>The wiring selected from the original cartridge image.</summary>
    public HandheldControls Controls { get; }

    /// <summary>Whether the machine resumed the saved running state.</summary>
    public bool Resumed { get; }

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
        CartridgeFormat format = Detect(cartridge.Contents, bootPath);
        HandheldControls controls = catalog.Resolve(cartridge.Contents, profile);
        RequireCompatible(controls, format);
        return controls.Family switch
        {
            ChipFamily.Gpl162xx => new DeviceSession(controls, policy, NandSession.OpenFile(cartridge, savePath)),
            _ => new DeviceSession(controls, policy, SpiSession.LoadFile(cartridge, bootPath, savePath))
        };
    }

    /// <summary>Open a previously identified in-memory cartridge in independent boot mode.</summary>
    public static DeviceSession Open(byte[] game, HandheldControls controls, byte[]? save,
        CheckpointPolicy policy = CheckpointPolicy.ResumeIfCompatible)
    {
        CartridgeFormat format = Detect(game, null);
        RequireCompatible(controls, format);
        return controls.Family switch
        {
            ChipFamily.Gpl162xx => new DeviceSession(controls, policy, new NandSession(game, save)),
            _ => new DeviceSession(controls, policy, SpiSession.LoadIndependent(game, save))
        };
    }

    private static CartridgeFormat Detect(ReadOnlySpan<byte> game, string? bootPath)
    {
        CartridgeFormat? format = CartridgeFile.DetectFormat(game);
        if (bootPath is not null)
        {
            if (format == CartridgeFormat.Nand)
            {
                throw new InvalidDataException("A NAND cartridge uses its own loader. Omit the reference boot ROM.");
            }
            // The reference BIOS can boot SPI images without an independent boot header.
            return CartridgeFormat.Spi;
        }
        return format ?? throw new NotSupportedException("Expected GP-SPIF-HEADER or a raw NAND boot header. Headerless SPI images require a reference BIOS.");
    }

    private static void RequireCompatible(HandheldControls controls, CartridgeFormat format)
    {
        if (controls.Cartridge != format)
        {
            throw new InvalidDataException($"Profile '{controls.Id}' does not match the cartridge format.");
        }
    }

    private DeviceSession(HandheldControls controls, CheckpointPolicy policy, NandSession nand)
    {
        if (policy == CheckpointPolicy.RequireResume)
        {
            throw new InvalidDataException("NAND saves contain EEPROM data only and cannot resume a running checkpoint.");
        }
        Controls = controls;
        _nand = nand;
        Machine = nand.Machine;
        nand.Machine.PortD = (controls.Definition.Eeprom ?? throw new InvalidDataException("Missing EEPROM wiring."))
            .Connect(nand.Eeprom);
        controls.ConfigureHardware(Machine);
    }

    private DeviceSession(HandheldControls controls, CheckpointPolicy policy, SpiSession spi)
    {
        Controls = controls;
        _spi = spi;
        Machine = spi.Machine;
        Resumed = policy != CheckpointPolicy.ColdBoot && Restore(policy);
        controls.ConfigureHardware(spi.Machine);
    }

    private bool Restore(CheckpointPolicy policy)
    {
        if (!SpiSession.RestoreSession())
        {
            if (policy != CheckpointPolicy.ResumeIfCompatible && SpiSession.LastRestoreError is string error)
            {
                throw new InvalidDataException($"Initial checkpoint cannot be restored: {error}");
            }
            if (policy == CheckpointPolicy.RequireResume)
            {
                throw new InvalidDataException("The save has no resumable session.");
            }
            return false;
        }
        if (Controls.Definition.MatchesCheckpointHardware(SpiSession.Machine))
        {
            return true;
        }
        if (policy != CheckpointPolicy.ResumeIfCompatible)
        {
            throw new InvalidDataException("Initial checkpoint uses different device hardware.");
        }
        // A different board needs firmware initialization. Keep its saved flash and RTC.
        SpiSession.Machine.Reset();
        return false;
    }
}
