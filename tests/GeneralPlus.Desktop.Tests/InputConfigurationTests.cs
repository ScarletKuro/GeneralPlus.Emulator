// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;
using System.Reflection;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;

namespace GeneralPlus.Desktop.Tests;

internal static partial class InputConfigurationTests
{
    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"generalplus-input-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            CheckWindow(directory);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
        Console.WriteLine("PASS: custom profiles, key holds, display sync, motion, rotary controls and tool selectors.");
        RotaryTurnTimerTests.Run();
        ScreenContactTests.Run();
    }

    private static void CheckWindow(string directory)
    {
        string root = Path.Combine(directory, "profiles");
        string profiles = Path.Combine(root, "gpl951xx");
        Directory.CreateDirectory(profiles);
        File.WriteAllText(Path.Combine(profiles, "custom.json"), """
            {
              "id": "custom", "name": "Custom board", "isDefault": true,
              "display": {
                "syncPin": { "port": "A", "bit": 0, "activeLow": false } },
              "flash": { "manufacturerId": 200, "memoryType": 64 },
              "portDefaults": { "F": 4096 },
              "directions": {
                "left": [{ "port": "F", "bit": 0, "activeLow": false }],
                "right": [{ "port": "F", "bit": 1, "activeLow": false }],
                "up": [{ "port": "F", "bit": 2, "activeLow": false }],
                "down": [{ "port": "F", "bit": 3, "activeLow": false }]
              },
              "buttons": {
                "A": [{ "port": "E", "bit": 7, "activeLow": false }],
                "B": [{ "type": "powerKey" }, { "port": "C", "bit": 12, "activeLow": true }]
              }
            }
            """);
        foreach (string profile in new[] { "monster-ball-mecha-nage", "sumikko-gacha", "sumikko-catch", "tamagotchi-smart", "pixel-stars-dreamhouse" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "profiles", "gpl951xx", profile + ".json"),
                Path.Combine(profiles, profile + ".json"));
        }
        string bindings = Path.Combine(directory, "bindings.json");
        File.WriteAllText(bindings, """
            { "keyboard": { "button.A": ["Q", "W"], "button.B": ["R"], "direction.left": ["Left"], "motion.hold": ["T"], "app.pause": ["P"] } }
            """);
        string game = Path.Combine(directory, "synthetic.rom");
        var image = new byte[8388608];
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x7c), 0x9040);
        ushort[] program =
        [
            0x9309, 0x11, 0xd319, 0x705b,
            0x9309, 0x81, 0xd319, 0x7050,
            0x9309, 0x29, 0xd319, 0x705b,
            0x9309, 0x81, 0xd319, 0x7050,
            0x9309, 0x2c, 0xd319, 0x705b,
            0x9309, 0x81, 0xd319, 0x7050,
            0x9309, 0xf800, 0xd319, 0x705b,
            0x9309, 0xa1, 0xd319, 0x7050,
            0xee41
        ];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(0x80 + index * 2), program[index]);
        }
        File.WriteAllBytes(game, image);
        string secondGame = CreateLcdSelection(directory, profiles, image);
        string nandGame = CreateNandSelection(directory, Directory.CreateDirectory(Path.Combine(root, "gpl162xx")).FullName);

        Assembly desktop = Assembly.Load("GeneralPlus.Desktop");
        Type optionsType = desktop.GetType("GeneralPlus.Desktop.DesktopOptions", true)!;
        string[] arguments = ["--rom", game, "--controls", "custom", "--profiles", root, "--bindings", bindings, "--no-save"];
        object options = optionsType.GetMethod("Parse")!.Invoke(null, [arguments])!;
        using var window = (Form)Activator.CreateInstance(desktop.GetType("GeneralPlus.Desktop.EmulatorWindow", true)!, options)!;
        window.Show();
        Application.DoEvents();
        Invoke("SetPaused", true);
        var session = (DeviceSession)window.GetType().GetField("_session", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(window)!;
        var machine = session.SpiSession.Machine;
        Expect(machine is { UsesExternalLcd: false, Bus.Flash: { ManufacturerId: 0xc8, MemoryType: 0x40 } },
            "The selected board configures its display controller and flash chip before execution.");
        Expect(machine.Buttons[5] == 4096, "Board defaults must preserve the configured inactive strap levels.");
        Expect((machine.Bus.Read(0x7860) & 1) == 0, "The selected display connects its synchronization pin.");
        object[] command = [Message.Create(window.Handle, 0x100, (IntPtr)Keys.Left, IntPtr.Zero), Keys.Left];
        bool consumed = (bool)window.GetType().GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(window, command)!;
        Expect(consumed, "Mapped arrow keys are handled before WinForms dialog navigation consumes them.");
        Expect(machine.Buttons[5] == 4097, "A joystick direction works without a finger peripheral.");
        Key("OnKeyUp", Keys.Left);
        Expect(machine.Buttons[5] == 4096, "Releasing a direction must preserve board strap levels.");
        MenuStrip menu = window.Controls.OfType<MenuStrip>().Single();
        var controls = menu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "Controls");
        Expect(controls.DropDownItems.OfType<ToolStripMenuItem>().Any(item => item.Text == "Custom board"),
            "The menu must discover custom JSON profiles.");
        Expect((machine.Buttons[4] & 128) == 0, "Active-high button must start released.");
        Key("OnKeyDown", Keys.Z);
        Expect((machine.Buttons[4] & 128) == 0, "The old key must be unbound.");
        Key("OnKeyUp", Keys.Z);
        Key("OnKeyDown", Keys.Q);
        Key("OnKeyDown", Keys.W);
        Key("OnKeyUp", Keys.Q);
        Expect((machine.Buttons[4] & 128) != 0, "Releasing one key must preserve another held key.");
        Key("OnKeyUp", Keys.W);
        Expect((machine.Buttons[4] & 128) == 0, "Releasing all mapped keys must release the button.");
        Key("OnKeyDown", Keys.R);
        Expect((machine.Buttons[2] & 4096) == 0, "The remapped multi-signal button must drive its GPIO.");
        Key("OnKeyUp", Keys.R);
        Expect((machine.Buttons[2] & 4096) != 0, "The multi-signal button must release its GPIO.");

        Key("OnKeyDown", Keys.P);
        Key("OnKeyDown", Keys.P);
        bool paused = (bool)window.GetType().GetField("_paused", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(window)!;
        Expect(!paused, "Holding pause must toggle only once.");
        Key("OnKeyUp", Keys.P);
        Invoke("SetPaused", true);

        SelectBoard("Sumikko Catch");
        ComboBox selector = Descendants(window).OfType<ComboBox>()
            .Single(control => control.AccessibleName == "Accessory selection");
        Expect(selector.Visible && selector.Items.Cast<string>().SequenceEqual(["None", "Arm", "Food", "Hand"]),
            "The three physical stick names are available in the desktop selector.");
        Expect(Descendants(window).OfType<Button>().Any(button => button.Visible && button.Text == "Push in ↓")
            && Descendants(window).OfType<Button>().Any(button => button.Visible && button.Text == "Pull out ↑"),
            "Stick motion has dedicated controls alongside the three face buttons.");
        selector.SelectedIndex = 1;
        Expect((machine.Buttons[0] & 0x18) == 0, "Selecting the Arm stick drives identity three.");
        machine.Reset();
        Expect((machine.Buttons[0] & 0x18) == 0, "A selected physical tool survives a processor reset.");

        SelectBoard("Pixel Stars Dreamhouse");
        CheckBox cover = Descendants(window).OfType<CheckBox>()
            .Single(control => control.Visible && control.AccessibleName == "Cover: Open");
        Expect(!selector.Visible && !cover.Checked, "A two-position cover uses a toggle instead of the tool dropdown.");
        cover.Checked = true;
        Expect((machine.Buttons[5] & 0x2000) == 0 && cover.AccessibleName == "Cover: Closed",
            "Closing the cover drives its physical switch and shows the closed state.");
        cover.Checked = false;
        Expect((machine.Buttons[5] & 0x2000) != 0 && cover.AccessibleName == "Cover: Open",
            "Opening the cover releases its physical switch.");
        Expect(Descendants(window).OfType<Button>().Any(button => button.Visible && button.Text.StartsWith("✕ Back", StringComparison.Ordinal))
            && Descendants(window).OfType<Button>().Any(button => button.Visible && button.Text.StartsWith("○ Action", StringComparison.Ordinal)),
            "The face controls show their physical markings and meanings.");

        SelectBoard("Mecha Nage Monster Ball");
        Key("OnKeyDown", Keys.Left);
        machine.Advance(1000);
        Expect(machine.MotionSensor?.ReadRegister(1) == 0xc0, "The desktop tilt pad drives the attached motion sensor.");
        Key("OnKeyUp", Keys.Left);
        machine.Advance(1000);
        Expect(machine.MotionSensor?.ReadRegister(1) == 0 && machine.MotionSensor.ReadRegister(5) == 0x40,
            "Releasing tilt restores a stationary one-g sample.");

        SelectBoard("Sumikko Gacha");
        Key("OnKeyDown", Keys.Left);
        machine.Advance(1000);
        Expect(machine.MotionSensor is null && (machine.Buttons[4] & 1) == 0,
            "Switching boards connects the rotary controller and disconnects the IMU.");
        Key("OnKeyUp", Keys.Left);
        ushort contact = machine.Buttons[4];
        machine.Advance(100000);
        Expect(machine.Buttons[4] == contact, "Releasing a crank key stops its contacts.");
        Control dial = Descendants(window).Single(control => control.AccessibleName == "Rotating handle");
        Expect(dial.Visible, "The rotary board shows a draggable handle.");
        int turned = 0;
        dial.GetType().GetEvent("Turned")!.AddEventHandler(dial, new Action<int, int>((steps, _) => turned += steps));
        void DialMouse(string method, int x, int y)
        {
            dial.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(dial, [new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)]);
        }
        int dialX = dial.Width / 2;
        int dialY = dial.Height / 2;
        DialMouse("OnMouseDown", dialX + 30, dialY);
        DialMouse("OnMouseMove", dialX, dialY + 30);
        Expect(turned == 12, "A quarter turn moves a finite quarter revolution of encoder contacts.");
        DialMouse("OnMouseMove", dialX, dialY + 30);
        Expect(turned == 12, "Holding the handle still does not generate more movement.");
        DialMouse("OnMouseUp", dialX, dialY + 30);
        DialMouse("OnMouseMove", dialX - 30, dialY);
        Expect(turned == 12, "Releasing the handle ends the gesture.");
        SelectBoard("Tamagotchi Smart");
        var cardMenu = (ToolStripMenuItem)window.GetType().GetField("_cardMenu", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        Expect(cardMenu.Visible && cardMenu.Text == "TamaSma Card", "Selecting a card-capable board exposes its card slot menu.");
        var shake = (Control)window.GetType().GetField("_shakeButton", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(window)!;
        Expect(shake.Visible && shake.Text == "Shake · T", "Movement has a visible hold control and a configurable key.");
        Key("OnKeyDown", Keys.T);
        Expect((machine.Buttons[0] & 1) == 0, "Holding the movement key closes the contact.");
        shake.GetType().GetMethod("OnMouseDown", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(shake, [new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0)]);
        Key("OnKeyUp", Keys.T);
        Expect((machine.Buttons[0] & 1) == 0, "Releasing the key retains a mouse hold.");
        shake.GetType().GetMethod("OnMouseUp", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(shake, [new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0)]);
        Expect((machine.Buttons[0] & 1) != 0, "Releasing every movement source opens the contact.");

        CheckRomSelection(window, controls, secondGame, nandGame, game, directory);
        window.Close();

        Type bindingsType = desktop.GetType("GeneralPlus.Desktop.KeyboardBindings", true)!;
        string[] invalidBindings =
        [
            """{ "keyboard": { "app.puase": ["P"] } }""",
            """{ "keyboard": { "button.A": ["MissingKey"] } }""",
            """{ "keyboard": { "button.A": ["Q"], "button.A": ["W"] } }"""
        ];
        foreach (string invalid in invalidBindings)
        {
            File.WriteAllText(bindings, invalid);
            bool rejected = false;
            try
            {
                bindingsType.GetMethod("Load")!.Invoke(null, [bindings]);
            }
            catch (TargetInvocationException exception) when (exception.InnerException is InvalidDataException)
            {
                rejected = true;
            }
            Expect(rejected, "Malformed keyboard configuration must be rejected.");
        }

        void Key(string method, Keys key)
        {
            Invoke(method, new KeyEventArgs(key));
        }

        void SelectBoard(string name)
        {
            controls.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == name).PerformClick();
        }

        void Invoke(string method, object argument)
        {
            window.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, [argument]);
        }
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
