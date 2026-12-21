// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;

namespace GeneralPlus.Desktop.Tests;

internal static partial class DesktopMenuTests
{
    private static void CheckControls(Form window)
    {
        Menu(window, "Controls", "Punirunes").PerformClick();
        var session = (DeviceSession)window.GetType().GetField("_session", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(window)!;
        var machine = session.SpiSession.Machine;
        Control finger = Children(window).Single(control => control.AccessibleName == "Finger joystick");
        Expect(finger.Visible && Menu(window, "Controls", "Punirunes").Checked, "Punirunes shows finger controls.");
        Key("OnKeyDown", Keys.Z);
        Expect((machine.Buttons[5] & 0x4000) == 0, "The desktop maps Z to Punirunes button A.");
        Key("OnKeyUp", Keys.Z);
        Key("OnKeyDown", Keys.V);
        Key("OnKeyDown", Keys.Left);
        Expect((machine.Buttons[1] & 0x22) == 0x20, "V and arrow keys drive finger contact and direction.");
        Key("OnKeyUp", Keys.V);
        Key("OnKeyUp", Keys.Left);
        Mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 4, finger.Height / 2, 0));
        Expect((machine.Buttons[1] & 0x22) == 0x20, "Dragging the finger pad drives the same inputs.");
        Key("OnKeyDown", Keys.V);
        Mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 4, finger.Height / 2, 0));
        Expect((machine.Buttons[1] & 0x20) != 0, "Releasing the mouse preserves a keyboard-held finger.");
        Key("OnKeyUp", Keys.V);
        Expect((machine.Buttons[1] & 0x3e) == 0x1e, "Releasing the finger pad clears contact and direction.");
        byte[] checkpoint = machine.CreateCheckpoint();
        Task confirmReset = DesktopDialogDriver.DismissMessage("Cold boot");
        ButtonNamed(window, "Cold boot").PerformClick();
        confirmReset.GetAwaiter().GetResult();
        Expect(machine.Frames == 0 && (machine.Buttons[1] & 0x20) == 0,
            "A confirmed cold boot reapplies the inactive finger level.");
        Expect(machine.TryRestoreCheckpoint(checkpoint, out _), "The test can return to its paused checkpoint.");
        Menu(window, "Controls", "Monster Ball").PerformClick();
        Expect((machine.Buttons[0] & 15) == 0, "Monster Ball does not hold confirm at idle.");
        Key("OnKeyDown", Keys.X);
        Expect((machine.Buttons[0] & 15) == 2, "X drives the actual confirm input.");
        Key("OnKeyUp", Keys.X);
        // Monster Ball's firmware selects signed microphone data, as this paused checkpoint may not yet have.
        machine.Bus.Write(0x79b0, 0x1000);
        Key("OnKeyDown", Keys.B);
        Expect(machine.Bus.Read(0x79b4) == 30000, "B supplies the simulated microphone level.");
        Key("OnKeyUp", Keys.B);
        Expect(machine.Bus.Read(0x79b4) == 0, "Releasing B restores silence.");
        Menu(window, "Controls", "Automatic").PerformClick();
        Expect(!finger.Visible && Menu(window, "Controls", "Automatic").Checked,
            "Automatic mode returns an unknown test ROM to the default controls.");

        void Key(string method, Keys key)
        {
            window.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, [new KeyEventArgs(key)]);
        }

        void Mouse(string method, MouseEventArgs input)
        {
            finger.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(finger, [input]);
        }
    }
}
