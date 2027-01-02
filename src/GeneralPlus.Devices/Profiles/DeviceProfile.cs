// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// Board wiring loaded from one <c>profiles/&lt;family&gt;/*.json</c> file: the
/// GPIO pins the buttons and accessories drive, the display
/// and flash hardware, and the idle levels of the input ports.
/// </summary>
/// <remarks>
/// Deserialize with <see cref="ConfigurationJson"/> and call
/// <see cref="Validate"/> before use. A profile supports at most one
/// accessory controller.
/// </remarks>
public sealed partial class DeviceProfile
{
    /// <summary>The storage the board's cartridge uses; a GPL951xx profile may leave it out, for <c>spi</c>.</summary>
    public CartridgeFormat? Cartridge { get; init; }

    /// <summary>Serial storage on the GPL162xx board.</summary>
    public EepromProfile? Eeprom { get; init; }

    /// <summary>Optional removable serial-flash card slot.</summary>
    public CardSlotProfile? CardSlot { get; init; }
    /// <summary>Case-insensitive identifier of letters, digits and hyphens, selectable with <c>--controls</c>; <c>auto</c> is reserved.</summary>
    public string Id { get; init; } = "";
    /// <summary>Display name shown in the Controls menu.</summary>
    public string Name { get; init; } = "";
    /// <summary>Whether developer tools use this board for ROMs of its cartridge type that no profile lists.</summary>
    public bool IsDefault { get; init; }
    /// <summary>Case-insensitive 40-digit hexadecimal SHA1 hashes of complete ROM images that select this profile automatically.</summary>
    public string[] RomSha1 { get; init; } = [];

    /// <summary>Whether a complete ROM image is one that holds the <see cref="DumpedSave"/>.</summary>
    /// <param name="game">The image, as the ROM file holds it.</param>
    internal bool HoldsDumpedSave(RomImage game)
    {
        if (DumpedSave is null)
        {
            return false;
        }
        string[] images = DumpedSave.RomSha1.Length == 0 ? RomSha1 : DumpedSave.RomSha1;
        return images.Contains(game.Fingerprint.Sha1, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// One to four primary buttons keyed by case-sensitive alphanumeric ID,
    /// each driving its signals in array order.
    /// </summary>
    /// <remarks>
    /// Buttons are ordered by ordinal ID, which also defines their numeric
    /// replay slots.
    /// </remarks>
    public Dictionary<string, InputSignal[]> Buttons { get; init; } = new();
    /// <summary>
    /// Optional captions keyed by button ID, or by a wired joystick direction (left, right,
    /// up, down); an unlabelled button shows its ID and a direction its name.
    /// </summary>
    public Dictionary<string, string> Labels { get; init; } = new();
    /// <summary>Optional physical button markings, keyed by button ID; absent markings show the ID.</summary>
    public Dictionary<string, string> Symbols { get; init; } = new();
    /// <summary>
    /// Where a game controller has a button, keyed by button ID: one of its letters,
    /// its direction pad or its select button. Buttons left out take their usual place.
    /// </summary>
    public Dictionary<string, ControllerButton> Controller { get; init; } = new();
    /// <summary>
    /// Idle 16-bit input levels keyed by GPIO port letter A–F, supplying board
    /// straps and unused-input levels; ports not listed idle high.
    /// </summary>
    public Dictionary<string, ushort> PortDefaults { get; init; } = new();
    /// <summary>
    /// Standalone joystick signals keyed by <c>left</c>, <c>right</c>,
    /// <c>up</c> and <c>down</c>; empty when the board has no joystick.
    /// </summary>
    /// <remarks>
    /// When present it must contain all four directions and cannot combine
    /// with a finger, motion, rotary or sliding accessory.
    /// </remarks>
    public Dictionary<string, InputSignal[]> Directions { get; init; } = new();
    /// <summary>LCD geometry, controller and optional vertical-blank pin.</summary>
    public DisplayProfile Display { get; init; } = new();
    /// <summary>JEDEC identity reported by the board's SPI flash chip.</summary>
    public FlashProfile Flash { get; init; } = new();
    /// <summary>Where ROM images named by <see cref="RomSha1"/> hold a previous owner's save, for a game that should not start from it.</summary>
    public DumpedSaveProfile? DumpedSave { get; init; }
    /// <summary>Optional finger accessory with a contact signal and four direction signals.</summary>
    public FingerProfile? Finger { get; init; }
    /// <summary>Optional simulated microphone using ADC samples or sound-detector contacts.</summary>
    public MicrophoneProfile? Microphone { get; init; }
    /// <summary>Optional sword accessory with identity contacts and an insertion encoder.</summary>
    public SwordProfile? Sword { get; init; }
    /// <summary>Optional motion sensor on an I²C bus; it may accompany a finger accessory.</summary>
    public MotionProfile? Motion { get; init; }
    /// <summary>For a finger device with a motion sensor that is also played upside down: what turning it over changes.</summary>
    public FlipProfile? Flip { get; init; }
    /// <summary>For a device with a motion sensor that is held in front of the player and leaned: how it is held and its sensor mounted.</summary>
    public LeanProfile? Lean { get; init; }
    /// <summary>Optional two-contact quadrature crank.</summary>
    public RotaryProfile? Rotary { get; init; }
    /// <summary>Optional removable accessory identified by static GPIO contacts.</summary>
    public SelectorProfile? Selector { get; init; }
    /// <summary>Optional spring-return lever, controlled by left/right directions.</summary>
    public LeverProfile? Lever { get; init; }

    /// <summary>Independent brake and power levers that stay at the selected notch.</summary>
    public TrainLeversProfile? TrainLevers { get; init; }
    /// <summary>Optional gear lever that stays at the selected notch; it stands beside a <see cref="SteeringWheel"/>.</summary>
    public GearLeverProfile? GearLever { get; init; }
    /// <summary>Whether the left and right directions are the contacts a turned steering wheel closes.</summary>
    public bool SteeringWheel { get; init; }
    /// <summary>Optional battery handle that sends the <c>wireless</c> signals of buttons, directions and the selector.</summary>
    public WirelessHandleProfile? WirelessHandle { get; init; }
    /// <summary>Optional mat to stand, run and jump on, which takes the place of the directions.</summary>
    public FootMatProfile? FootMat { get; init; }
    /// <summary>Optional straw, stirred with the left/right directions and pushed with down.</summary>
    public StrawProfile? Straw { get; init; }
    /// <summary>Optional independent movement-switch contacts.</summary>
    public MotionContactProfile? MotionContact { get; init; }

    /// <summary>Optional four-region capacitive screen.</summary>
    public TouchScreenProfile? TouchScreen { get; init; }

    /// <summary>Optional sound or infrared link to another device of the same kind.</summary>
    public LinkProfile? Link { get; init; }

    /// <summary>Optional reader for cards with a printed barcode; it can accompany any controls.</summary>
    public BarcodeReaderProfile? BarcodeReader { get; init; }

    /// <summary>Optional NFC reader for cards the emulator makes itself; it can accompany any controls.</summary>
    public NfcReaderProfile? NfcReader { get; init; }
}
