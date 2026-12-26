// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>
/// An opened game: it continues its save where that was, with the clock advanced for the time away.
/// Each host adds where saves are stored.
/// </summary>
public abstract class RunningSession
{
    /// <param name="opened">The device, opened with its save.</param>
    protected RunningSession(DeviceSession opened)
    {
        Session = opened;
        Controls = opened.Controls;
        Resumed = opened.Resumed;
        Inputs = new DeviceInputs(Machine, Controls);
        if (Resumed && Session.OfflineSeconds(HostSeconds()) is { } away and > 0)
        {
            Session.AdvanceRtcSeconds(away);
            AdvancedSeconds = away;
        }
    }

    /// <summary>The opened device with its storage.</summary>
    public DeviceSession Session { get; }

    /// <summary>The running machine.</summary>
    public IMachine Machine => Session.Machine;

    /// <summary>The board's controls.</summary>
    public HandheldControls Controls { get; private set; }

    /// <summary>Applies the player's inputs to the machine.</summary>
    public DeviceInputs Inputs { get; private set; }

    /// <summary>Whether a running checkpoint was restored, rather than booting.</summary>
    public bool Resumed { get; }

    /// <summary>Seconds the game clock was advanced for the time away.</summary>
    public ulong AdvancedSeconds { get; }

    /// <summary>How long the last save held up emulation.</summary>
    public double LastSaveMilliseconds { get; protected set; }

    /// <summary>Restart with new wiring, retaining the current flash and RTC.</summary>
    public void SelectProfile(HandheldControls controls)
    {
        Session.ValidateProfile(controls);
        Inputs.Release();
        Machine.Reset();
        Controls = controls;
        Controls.ConfigureHardware(Machine);
        Inputs = new DeviceInputs(Machine, Controls);
    }

    /// <summary>Restart from power-on, retaining the current flash and RTC, with every accessory at rest.</summary>
    public void ColdBoot()
    {
        Machine.Reset();
        Controls.ConfigureHardware(Machine);
        Inputs.ResetHostModels();
        if (Controls.Selector is not null)
        {
            Inputs.SelectAccessory(0);
        }
        Inputs.Release();
    }

    /// <summary>The running session as a save container, taken now.</summary>
    public byte[] Capture()
    {
        long started = Stopwatch.GetTimestamp();
        byte[] container = Session.CreateSaveContainer(HostSeconds());
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return container;
    }

    /// <summary>The running session copied now, to encode over the next frames.</summary>
    public SaveCapture BeginCapture()
    {
        long started = Stopwatch.GetTimestamp();
        SaveCapture capture = Session.CaptureSave(HostSeconds());
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return capture;
    }

    /// <summary>The status line after opening.</summary>
    public virtual string StartStatus()
    {
        if (!Resumed)
        {
            return Controls.Cartridge == CartridgeFormat.Nand
                ? "Starting from NAND. The screen stays dark during EEPROM initialization."
                : "Started.";
        }
        return AdvancedSeconds > 0
            ? $"Resumed; the clock advanced {TimeSpan.FromSeconds(AdvancedSeconds):g} for time away."
            : "Resumed.";
    }

    private static long HostSeconds()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
