// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// The help dialog.
internal sealed partial class PlayerViewModel
{
    private bool _helpOpen;

    /// <summary>Whether the help dialog is open.</summary>
    public bool HelpOpen => _helpOpen;

    /// <summary>How to start the open game.</summary>
    public string HelpStart { get; private set; } = "";

    /// <summary>The device's controls.</summary>
    public IReadOnlyList<HelpLine> HelpControls { get; private set; } = [];

    /// <summary>Further advice.</summary>
    public IReadOnlyList<string> HelpTips { get; private set; } = [];

    /// <summary>What does not work.</summary>
    public IReadOnlyList<string> HelpMissing { get; private set; } = [];

    /// <summary>The app's own keys.</summary>
    public IReadOnlyList<HelpLine> HelpEmulatorKeys { get; private set; } = [];

    /// <summary>Explain the open game and hold it meanwhile.</summary>
    public void ShowHelp()
    {
        if (DialogOpen || Client.Controls is not { } controls)
        {
            return;
        }
        DeviceHelp help = DeviceHelp.For(controls, Client.CanLink);
        HelpStart = help.Start;
        HelpControls = [.. help.Controls.Select(control =>
            new HelpLine(control.Name, control.Action, [.. control.Keys.Select(Keys.NameFor)], Client.ControllerConnected ? control.Buttons : []))];
        HelpTips = help.Tips;
        HelpMissing = help.Missing;
        HelpEmulatorKeys =
        [
            new HelpLine("Pause or resume", "", [Keys.NameFor("Space")], Client.ControllerConnected ? ["Start"] : []),
            new HelpLine("Sound on or off", "", [Keys.NameFor("KeyM")], []),
            new HelpLine("Fullscreen", "", ["F11"], []),
            new HelpLine("Save now", "", ["Ctrl+S"], []),
            new HelpLine("Open a ROM", "", ["Ctrl+O"], []),
            new HelpLine("This help", "", ["F1"], []),
        ];
        _helpOpen = true;
        HoldGame();
    }
}
