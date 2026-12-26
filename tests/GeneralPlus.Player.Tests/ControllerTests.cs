// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
using SDL;
using Xunit;
using static SDL.SDL3;

namespace GeneralPlus.Player.Tests;

/// <summary>Playing with a game controller in the real window, and reading one through SDL.</summary>
public sealed class ControllerTests : WindowTest
{
    [Fact]
    public Task AControllerPlaysPausesAndShowsItsButtons()
    {
        return OnInterfaceThread(async () =>
        {
            var controllers = new TestControllers();
            MainWindow window = await OpenWindowAsync(controllers: controllers);
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("tamagotchi-smart");
            PlayerViewModel player = window.Player;
            window.Activate();
            controllers.Connected = true;
            await Until(() => player.Client.ControllerConnected);

            controllers.Held = new ControllerState(1 << (int)ControllerButton.Start);
            await Until(() => player.Client.Paused);
            controllers.Held = default;
            await Task.Delay(50);
            player.ShowHelp();
            Assert.Equal(["A"], player.HelpControls[0].Buttons);
            await CaptureAsync(window, "help-controller");

            // The dialog is not a controller's to answer.
            controllers.Held = new ControllerState(1 << (int)ControllerButton.Start);
            await Task.Delay(50);
            Assert.True(player.HelpOpen);
            controllers.Held = default;
            player.CloseDialog();

            // Held when a dialog opens: let go, though nothing changed on the controller.
            await player.Client.SelectProfileAsync("kenshi-no-michi");
            controllers.Held = new ControllerState(1 << (int)ControllerButton.Y);
            await Until(() => player.Client.SwordDepth > 0);
            player.ShowHelp();
            await Until(() => player.Client.SwordDepth == 0);
            player.CloseDialog();
            controllers.Held = default;

            controllers.Connected = false;
            await Until(() => !player.Client.ControllerConnected);
            window.Close();
            Assert.True(controllers.Disposed);
        });
    }

    [Fact]
    public unsafe void SdlFindsAControllerAndReadsIt()
    {
        using SdlControllerSource? controllers = SdlControllerSource.Open();
        Assert.NotNull(controllers);
        controllers.Read();
        SDL_VirtualJoystickDesc description;
        SDL_INIT_INTERFACE(out description);
        description.type = (ushort)SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD;
        description.naxes = (ushort)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_COUNT;
        description.nbuttons = (ushort)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT;
        SDL_JoystickID id = SDL_AttachVirtualJoystick(&description);
        Assert.NotEqual(0u, (uint)id);
        controllers.Read();
        Assert.True(controllers.Connected);

        SDL_Joystick* joystick = SDL_OpenJoystick(id);
        SDL_SetJoystickVirtualButton(joystick, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, true);
        SDL_SetJoystickVirtualButton(joystick, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT, true);
        SDL_SetJoystickVirtualAxis(joystick, (int)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY, short.MinValue);
        SDL_SetJoystickVirtualAxis(joystick, (int)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER, short.MaxValue);
        // SDL takes virtual changes in with one read and gives them with the next.
        controllers.Read();
        ControllerState held = controllers.Read();
        Assert.True(held.Holds(ControllerButton.A));
        Assert.True(held.Holds(ControllerButton.Left));
        Assert.True(held.Holds(ControllerButton.RightTrigger));
        Assert.False(held.Holds(ControllerButton.B));
        Assert.True(held.LeftY <= -1);

        SDL_CloseJoystick(joystick);
        SDL_DetachVirtualJoystick(id);
        controllers.Read();
        Assert.Equal(0, controllers.Read().Buttons);
    }
}
