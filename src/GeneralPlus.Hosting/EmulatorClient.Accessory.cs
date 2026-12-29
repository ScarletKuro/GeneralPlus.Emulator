// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// The removable accessory or the sword, and the keys that slide one in and out.
public sealed partial class EmulatorClient
{
    private void SetLever(InputCommand command)
    {
        bool brake = command.Action == InputActions.Brake;
        if (command.Value is < 0 or > 2 || command.Value == (brake ? Brake : Power))
        {
            return;
        }
        if (brake)
        {
            Brake = command.Value;
        }
        else
        {
            Power = command.Value;
        }
        _host.SendInput(command);
        Changed?.Invoke();
    }

    // All the way in takes about a second, slow enough to stop halfway.
    private static readonly TimeSpan SlideInterval = TimeSpan.FromSeconds(1.0 / 30);
    private bool _slideInHeld;
    private bool _slideOutHeld;
    private bool _sliding;

    /// <summary>Selected accessory or physical switch position.</summary>
    public int SelectedAccessory { get; private set; }

    /// <summary>How far the accessory is to go in, from 0 (out) to its encoder's travel.</summary>
    public int AccessoryDepth { get; private set; }

    /// <summary>Choose a device's persistent switch position, or an accessory, which starts outside.</summary>
    public void SelectAccessory(int index)
    {
        if (Controls?.Selector is not { } selector || index < 0 || index >= selector.Choices.Length)
        {
            return;
        }
        _host.SelectAccessory(index);
        SelectedAccessory = index;
        AccessoryDepth = 0;
        Changed?.Invoke();
    }

    /// <summary>
    /// Slide the chosen accessory to a depth. A drag in progress is not <paramref name="settled"/>:
    /// the control draws it itself, so <see cref="Changed"/> waits for the end.
    /// </summary>
    public void MoveAccessory(int depth, bool settled = true)
    {
        if (Controls?.Selector?.Encoder?.MaximumPosition is not { } maximum || SelectedAccessory == 0)
        {
            return;
        }
        depth = Math.Clamp(depth, 0, maximum);
        if (depth != AccessoryDepth)
        {
            AccessoryDepth = depth;
            _host.SendInput(new InputCommand(InputActions.SelectorDepth, depth));
        }
        if (settled)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Choose a sword, from 1. One that is in is pulled out first; the device takes the next
    /// once it is.
    /// </summary>
    public void SelectSword(int sword)
    {
        if (Controls?.Sword is not { } swords || sword < 1 || sword > swords.Identities.Length || sword == Sword)
        {
            return;
        }
        MoveSword(0, settled: false);
        Sword = sword;
        _host.SendInput(new InputCommand(InputActions.SwordSelect, sword));
        Changed?.Invoke();
    }

    /// <summary>Move the sword to a depth, telling the interface once it has <paramref name="settled"/>.</summary>
    public void MoveSword(int depth, bool settled = true)
    {
        if (Controls?.Sword is not { } sword)
        {
            return;
        }
        depth = Math.Clamp(depth, 0, sword.MaximumDepth);
        if (depth != SwordDepth)
        {
            SwordDepth = depth;
            _host.SendInput(new InputCommand(InputActions.SwordDepth, depth));
        }
        if (settled)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Move whichever the device has, the stick or the sword.</summary>
    public void Slide(int depth, bool settled = true)
    {
        if (Controls?.Sword is not null)
        {
            MoveSword(depth, settled);
        }
        else
        {
            MoveAccessory(depth, settled);
        }
    }

    private void HoldSlideKey(int direction, bool down)
    {
        if (direction > 0)
        {
            _slideInHeld = down;
        }
        else
        {
            _slideOutHeld = down;
        }
        if (down && !_sliding)
        {
            _ = SlideWhileHeldAsync();
        }
    }

    private void ReleaseSlideKeys()
    {
        _slideInHeld = false;
        _slideOutHeld = false;
    }

    // Runs on the interface's thread, as the key events do.
    private async Task SlideWhileHeldAsync()
    {
        _sliding = true;
        while (_slideInHeld || _slideOutHeld)
        {
            int step = (_slideInHeld ? 1 : 0) - (_slideOutHeld ? 1 : 0);
            if (step != 0)
            {
                Slide((Controls?.Sword is null ? AccessoryDepth : SwordDepth) + step);
            }
            await Task.Delay(SlideInterval);
        }
        _sliding = false;
    }
}
