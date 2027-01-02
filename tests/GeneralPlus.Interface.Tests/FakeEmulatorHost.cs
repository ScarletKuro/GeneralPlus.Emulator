// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Hosting;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Devices;

namespace GeneralPlus.Interface.Tests;

/// <summary>A host that records the interface's commands and answers as configured.</summary>
internal sealed class FakeEmulatorHost : IEmulatorHost
{
    public List<int> AccessoryChoices { get; } = [];

    public List<CardCommand> CardCommands { get; } = [];

    public CardSlotState CardResult { get; set; } = new([], null, null);

    public IEmulatorEvents? Events { get; private set; }

    public bool? StartedWithCompiledCode { get; private set; }

    public bool CompiledCodeAvailable { get; set; } = true;

    public bool FillsScreen { get; set; }

    public bool FiltersFilesByExtension { get; set; } = true;

    public bool PicksFiles { get; set; }

    /// <summary>What the player picks, or null when they go back.</summary>
    public Func<HostFile?> Picked { get; set; } = () => null;

    public Task<HostFile?> PickFileAsync() => Task.FromResult(Picked());

    public (string FileName, string Json)? ExportedProfile { get; private set; }

    /// <summary>What an import waits for.</summary>
    public Task BeforeImport { get; set; } = Task.CompletedTask;

    public async Task<ProfileImport> ImportProfileAsync(string json, ChipFamily? game)
    {
        await BeforeImport;
        try
        {
            Catalog = Catalog.WithImport(json, game, out HandheldControls imported);
            return new ProfileImport(Catalog, imported);
        }
        catch (InvalidDataException exception)
        {
            throw new EmulatorHostException(exception.Message, exception);
        }
    }

    public Task<DeviceProfileCatalog> RemoveProfileAsync(string id)
    {
        return Task.FromResult(Catalog = Catalog.WithoutImport(id));
    }

    public Task ExportProfileAsync(string fileName, string json)
    {
        ExportedProfile = (fileName, json);
        return Task.CompletedTask;
    }

    public string? StartFailure { get; set; }

    public HostLaunch? Launch { get; set; }

    public string? OpenFailure { get; set; }

    public string? ExportFailure { get; set; }

    public string OpenStatus { get; set; } = "Playing the game";

    public byte[]? OpenedRom { get; private set; }

    public byte[]? ImportedSave { get; private set; }

    public List<(int Input, bool Down)> Inputs { get; } = [];

    public List<int> HandleTurns { get; } = [];

    public List<(DeviceMotionUse Use, bool RequestPermission)> DeviceMotionChanges { get; } = [];

    public DeviceMotionStatus DeviceMotionResult { get; set; }

    public List<bool> Paused { get; } = [];

    public List<bool> Muted { get; } = [];

    public List<float> Volumes { get; } = [];

    public List<bool> CompiledCode { get; } = [];

    public int Saves { get; private set; }

    public int ColdBoots { get; private set; }

    public string? ColdBootFailure { get; set; }

    public string? ImportFailure { get; set; }

    public string OpenedProfile { get; private set; } = "auto";

    public List<string> SelectedProfiles { get; } = [];

    public string? ProfileFailure { get; set; }

    /// <summary>Runs while the device restarts, before the host answers.</summary>
    public Action? Restarted { get; set; }

    public LinkMethods Methods { get; set; } = LinkMethods.Nearby | LinkMethods.Internet;

    public LinkMethods LinkMethodsFor(LinkProfile link) => Methods;

    public string? LinkFailure { get; set; }

    public List<string> LinkCodes { get; } = [];

    public Task<string> InviteAsync()
    {
        Events?.OnLinkStatus(new LinkStatus(LinkState.Hosting, "Send the code"));
        return Task.FromResult("INVITE");
    }

    /// <summary>When set, a reply code takes until the test gives it.</summary>
    public TaskCompletionSource<string>? PendingReply { get; set; }

    public Task<string> AnswerInviteAsync(string invite)
    {
        if (LinkFailure is not null)
        {
            throw new EmulatorHostException(LinkFailure);
        }
        LinkCodes.Add(invite);
        Events?.OnLinkStatus(new LinkStatus(LinkState.Searching, "Send the reply"));
        return PendingReply?.Task ?? Task.FromResult("REPLY");
    }

    public LinkStatus AcceptResult { get; set; } = new(LinkState.Connected, "Linked");

    public Task AcceptReplyAsync(string reply)
    {
        if (LinkFailure is not null)
        {
            throw new EmulatorHostException(LinkFailure);
        }
        LinkCodes.Add(reply);
        Events?.OnLinkStatus(AcceptResult);
        return Task.CompletedTask;
    }

    public List<LinkMode> LinkModes { get; } = [];

    public LinkStatus LinkResult { get; set; } = new(LinkState.Hosting, "Waiting");

    public Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        LinkModes.Add(mode);
        return Task.FromResult(LinkResult);
    }

    public void SelectAccessory(int index)
    {
        AccessoryChoices.Add(index);
    }

    public List<InputCommand> Commands { get; } = [];

    public void SendInput(InputCommand command)
    {
        Commands.Add(command);
    }

    public Task<CardSlotState> CardAsync(CardCommand command)
    {
        CardCommands.Add(command);
        return Task.FromResult(CardResult);
    }

    public Task<DeviceMotionStatus> SetDeviceMotionAsync(DeviceMotionUse use, bool requestPermission = false)
    {
        DeviceMotionChanges.Add((use, requestPermission));
        return Task.FromResult(use != DeviceMotionUse.None ? DeviceMotionResult : DeviceMotionStatus.Unavailable);
    }

    public Task<string> ColdBootAsync()
    {
        ColdBoots++;
        Restarted?.Invoke();
        return ColdBootFailure is null
            ? Task.FromResult("Device restarted (cold boot). Flash progress kept.")
            : throw new EmulatorHostException(ColdBootFailure);
    }

    public Devices.Profiles.DeviceProfileCatalog Catalog { get; set; } = Profiles.Catalog();

    public Task<HostStart> StartAsync(IEmulatorEvents events, bool compiledCode)
    {
        Events = events;
        StartedWithCompiledCode = compiledCode;
        if (StartFailure is not null)
        {
            throw new EmulatorHostException(StartFailure);
        }
        return Task.FromResult(new HostStart(Catalog, CompiledCodeAvailable, Launch));
    }

    public Task<string> SelectProfileAsync(string profile)
    {
        if (ProfileFailure is not null)
        {
            throw new EmulatorHostException(ProfileFailure);
        }
        SelectedProfiles.Add(profile);
        Restarted?.Invoke();
        return Task.FromResult("Device profile changed.");
    }

    /// <summary>Answers for the next game to open, when the test decides; null answers at once.</summary>
    public TaskCompletionSource<string?>? Opening { get; set; }

    /// <summary>How many attempts to save the running game fail.</summary>
    public int SaveFailures { get; set; }

    public Task<string?> OpenGameAsync(string name, RomImage rom, string profile, bool discardUnsaved = false)
    {
        if (OpenedRom is not null && SaveFailures > 0 && !discardUnsaved)
        {
            SaveFailures--;
            return Task.FromResult<string?>(null);
        }
        OpenedRom = rom.Contents;
        OpenedProfile = profile;
        if (Opening is { } opening)
        {
            return opening.Task;
        }
        return OpenFailure is null ? Task.FromResult<string?>(OpenStatus) : throw new EmulatorHostException(OpenFailure);
    }

    public Task<string> ImportSaveAsync(byte[] container)
    {
        if (ImportFailure is not null)
        {
            throw new EmulatorHostException(ImportFailure);
        }
        ImportedSave = container;
        HasPreviousSave = true;
        return Task.FromResult("Save imported");
    }

    public bool HasPreviousSave { get; set; }

    public int PreviousSavesRestored { get; private set; }

    public Task<bool> HasPreviousSaveAsync() => Task.FromResult(HasPreviousSave);

    public Task<string> RestorePreviousSaveAsync()
    {
        PreviousSavesRestored++;
        return Task.FromResult("Previous save restored");
    }

    public Task ExportSaveAsync()
    {
        return ExportFailure is null ? Task.CompletedTask : throw new EmulatorHostException(ExportFailure);
    }

    public void SetInput(int input, bool down)
    {
        Inputs.Add((input, down));
    }

    public void SetTouchRegion(int region)
    {
        TouchRegions.Add(region);
    }

    public List<int> TouchRegions { get; } = [];

    public void TurnHandle(int detents)
    {
        HandleTurns.Add(detents);
    }

    public void SetPaused(bool paused)
    {
        Paused.Add(paused);
    }

    public void SetMuted(bool muted)
    {
        Muted.Add(muted);
    }

    public void SetVolume(float gain)
    {
        Volumes.Add(gain);
    }

    public void Save()
    {
        Saves++;
    }

    public void SetCompiledCode(bool enabled)
    {
        CompiledCode.Add(enabled);
    }
}
