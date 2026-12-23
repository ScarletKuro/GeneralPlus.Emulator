// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// The removable accessory, and the keys that slide one in and out.
public sealed partial class EmulatorClient
{
    // All the way in takes two thirds of a second, slow enough to stop halfway.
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
            int depth = AccessoryDepth + (_slideInHeld ? 1 : 0) - (_slideOutHeld ? 1 : 0);
            if (depth != AccessoryDepth)
            {
                MoveAccessory(depth);
            }
            await Task.Delay(SlideInterval);
        }
        _sliding = false;
    }
}
