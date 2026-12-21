// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// Board wiring loaded from one <c>profiles/&lt;family&gt;/*.json</c> file: the
/// chip family, which GPIO pins the buttons and accessories drive, the display
/// and flash hardware, and the idle levels of the input ports.
/// </summary>
/// <remarks>
/// Deserialize with <see cref="ConfigurationJson"/> and call
/// <see cref="Validate"/> before use. A profile supports at most one
/// accessory controller.
/// </remarks>
public sealed partial class DeviceProfile
{
    /// <summary>
    /// The board's chip family, one of <see cref="SystemOnChip.Supported"/>;
    /// <see cref="SystemOnChip.Gpl951xx"/> when the file names none.
    /// </summary>
    public string Soc { get; init; } = SystemOnChip.Gpl951xx;
    /// <summary>Serial storage on the NAND board.</summary>
    public EepromProfile? Eeprom { get; init; }

    /// <summary>Optional removable serial-flash card slot.</summary>
    public CardSlotProfile? CardSlot { get; init; }
    /// <summary>Case-insensitive identifier of letters, digits and hyphens, selectable with <c>--controls</c>; <c>auto</c> is reserved.</summary>
    public string Id { get; init; } = "";
    /// <summary>Display name shown in the Controls menu.</summary>
    public string Name { get; init; } = "";
    /// <summary>Whether automatic selection falls back to this profile when no ROM fingerprint matches; exactly one loaded profile must set it.</summary>
    public bool IsDefault { get; init; }
    /// <summary>Case-insensitive 40-digit hexadecimal SHA1 hashes of complete ROM images that select this profile automatically.</summary>
    public string[] RomSha1 { get; init; } = [];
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
    /// <summary>Short operating hint shown beside the controls, such as how to power the board on.</summary>
    public string Help { get; init; } = "";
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
    /// with a finger, motion, rotary or selector accessory.
    /// </remarks>
    public Dictionary<string, InputSignal[]> Directions { get; init; } = new();
    /// <summary>LCD geometry, controller and optional vertical-blank pin.</summary>
    public DisplayProfile Display { get; init; } = new();
    /// <summary>JEDEC identity reported by the board's SPI flash chip.</summary>
    public FlashProfile Flash { get; init; } = new();
    /// <summary>Optional finger accessory with a contact signal and four direction signals.</summary>
    public FingerProfile? Finger { get; init; }
    /// <summary>Optional simulated microphone using ADC samples or sound-detector contacts.</summary>
    public MicrophoneProfile? Microphone { get; init; }
    /// <summary>Optional sword accessory with identity contacts and an insertion encoder.</summary>
    public SwordProfile? Sword { get; init; }
    /// <summary>Optional SH3001 motion sensor on GPIO-driven I²C.</summary>
    public MotionProfile? Motion { get; init; }
    /// <summary>Optional two-contact quadrature crank.</summary>
    public RotaryProfile? Rotary { get; init; }
    /// <summary>Optional removable accessory identified by static GPIO contacts.</summary>
    public SelectorProfile? Selector { get; init; }
    /// <summary>Optional spring-return lever, controlled by left/right directions.</summary>
    public LeverProfile? Lever { get; init; }
    /// <summary>Optional independent movement-switch contacts.</summary>
    public MotionContactProfile? MotionContact { get; init; }

    /// <summary>Optional four-region capacitive screen.</summary>
    public TouchScreenProfile? TouchScreen { get; init; }

    /// <summary>Optional sound link to another device of the same kind.</summary>
    public LinkProfile? Link { get; init; }
}
