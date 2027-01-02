// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

public sealed partial class DeviceProfile
{
    /// <summary>
    /// Checks the profile's identity, signal wiring, display and flash
    /// settings and accessory parameters, and rejects any pin driven by more
    /// than one input.
    /// </summary>
    /// <exception cref="InvalidDataException">The profile is invalid.</exception>
    public void Validate(ChipFamily family)
    {
        ValidateFamily(family);
        if (CardSlot is { } slot)
        {
            if (string.IsNullOrWhiteSpace(slot.Name) || slot.ChipSelect is null)
            {
                throw new InvalidDataException("A card slot needs a name and chip select.");
            }
            slot.ChipSelect.Validate();
            if (slot.Signatures is null || slot.Signatures.Count == 0 || slot.Signatures.Any(signature => signature?.Text is null
                || signature.Text.Length is < 1 or > 64 || signature.Text.Any(character => character is < (char)32 or > (char)126)
                || signature.Offset < 0 || signature.Offset + signature.Text.Length > 4096))
            {
                throw new InvalidDataException("A card slot needs header signatures: printable ASCII text within the 4 KiB header.");
            }
            if (slot.ChipSelect.Type != "gpio")
            {
                throw new InvalidDataException("A card slot requires a GPIO chip select.");
            }
        }
        bool panelSize = Display is { ExternalLcd: true, Width: >= 1 and <= 512, Height: >= 1 and <= 256 }
            || Display is { ExternalLcd: false, Width: null, Height: null };
        if (Display is null || !panelSize || Display.LcdBusWidth is not (8 or 16)
            || Display.Rotation is not (0 or 90 or 180 or 270) || Flash is null)
        {
            throw new InvalidDataException("Invalid display or flash chip configuration.");
        }
        if (Display.SyncPin is { } sync)
        {
            sync.Validate();
            if (sync.Type != "gpio")
            {
                throw new InvalidDataException("Display synchronization requires a GPIO pin.");
            }
        }
        char lastPort = family == ChipFamily.Gpl162xx ? 'D' : 'F';
        if (PortDefaults is null || PortDefaults.Keys.Any(port => port.Length != 1 || port[0] < 'A' || port[0] > lastPort))
        {
            throw new InvalidDataException($"Port defaults must use uppercase GPIO ports A through {lastPort}.");
        }
        // A joystick, or a rocker on one axis: up and down, or left and right.
        string[][] directionSets = [["left", "right", "up", "down"], ["up", "down"], ["left", "right"]];
        // A steering wheel may have buttons for left and right as well, which its directions then press as they turn it.
        bool wheelButtons = Lean?.WheelDegrees is not null && Directions?.ContainsKey("up") == false;
        // The directions of a sword are buttons on its hilt.
        bool swordButtons = Lean?.AimButton is not null;
        if (Directions is null || (Directions.Count != 0
                                   && (!directionSets.Any(set => set.Length == Directions.Count && set.All(Directions.ContainsKey))
                                       || Finger is not null || (Motion is not null && !wheelButtons && !swordButtons) || Rotary is not null || Selector?.Encoder is not null
                                       || Sword is not null || TouchScreen is not null)))
        {
            throw new InvalidDataException("Joystick directions must contain left, right, up and down, or one axis (up and down, or left and right), and are the board's only special control.");
        }
        foreach (InputSignal[] signals in Directions.Values)
        {
            ValidateSignals(signals);
        }
        if (string.IsNullOrWhiteSpace(Id) || Id.Equals("auto", StringComparison.OrdinalIgnoreCase)
            || Id.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-')
            || string.IsNullOrWhiteSpace(Name))
        {
            throw new InvalidDataException("A profile needs a name and a unique alphanumeric/hyphen id other than auto.");
        }
        if (Buttons is null || Buttons.Count is < 1 or > 4)
        {
            throw new InvalidDataException("A profile must declare between one and four primary buttons.");
        }
        foreach ((string button, InputSignal[] signals) in Buttons)
        {
            if (string.IsNullOrWhiteSpace(button) || button.Any(character => !char.IsAsciiLetterOrDigit(character)))
            {
                throw new InvalidDataException("Button names must be alphanumeric.");
            }
            ValidateSignals(signals);
        }
        if (Labels is null || Labels.Any(label => (!Buttons.ContainsKey(label.Key) && !Directions.ContainsKey(label.Key))
                                                  || string.IsNullOrWhiteSpace(label.Value)))
        {
            throw new InvalidDataException("Labels must name existing buttons or joystick directions and contain text.");
        }
        if (Symbols is null || Symbols.Any(symbol => !Buttons.ContainsKey(symbol.Key) || string.IsNullOrWhiteSpace(symbol.Value)))
        {
            throw new InvalidDataException("Symbols must name existing buttons and contain text.");
        }
        if (Controller is null || Controller.Values.Distinct().Count() != Controller.Count
            || Controller.Any(place => !Buttons.ContainsKey(place.Key) || !IsButtonPlace(place.Value)))
        {
            throw new InvalidDataException("Controller must give existing buttons different places: a, b, x, y, select, up, down, left or right.");
        }
        if (RomSha1 is null || RomSha1.Any(hash => hash is null || hash.Length != 40 || !hash.All(Uri.IsHexDigit)))
        {
            throw new InvalidDataException("ROM fingerprints must be 40 hexadecimal SHA1 characters.");
        }
        DumpedSave?.Validate(RomSha1);
        if (DumpedSave is not null && (family != ChipFamily.Gpl951xx || RomSha1.Length == 0))
        {
            throw new InvalidDataException("A dumped save needs an identified SPI flash image.");
        }
        if (Microphone is { } microphone)
        {
            if (microphone.Signals is null || microphone.Level == 0
                || (microphone.Level is null && microphone.Signals.Length == 0))
            {
                throw new InvalidDataException("A microphone needs a nonzero ADC level or sound-detector signals.");
            }
            if (microphone.Signals.Length != 0)
            {
                ValidateSignals(microphone.Signals);
            }
        }
        if (Finger is not null)
        {
            ValidateSignals(Finger.Contact);
            string[] directions = ["left", "right", "up", "down"];
            if (Finger.Directions is null || Finger.Directions.Count != 4
                || directions.Any(direction => !Finger.Directions.ContainsKey(direction)))
            {
                throw new InvalidDataException("Finger directions must contain left, right, up and down.");
            }
            foreach (InputSignal[] signals in Finger.Directions.Values)
            {
                ValidateSignals(signals);
            }
        }
        if (Sword is not null)
        {
            ValidateSignals(Sword.IdentityPins);
            ValidateSignals(Sword.EncoderPins);
            if (Sword.IdentityPins.Length != 2 || Sword.EncoderPins.Length != 2
                                               || Sword.IdentityPins.Concat(Sword.EncoderPins).Any(signal => signal.Type != "gpio") || Sword.Identities is null || Sword.Identities.Length is < 1 or > 3
                                               || Sword.Identities.Any(identity => identity?.Handle is null || identity.Wrap is null || identity.Blade is null || string.IsNullOrWhiteSpace(identity.Name)
                                                   || identity.Value is < 1 or > 3
                                                   || !IsColor(identity.Handle) || !IsColor(identity.Wrap) || !IsColor(identity.Blade)
                                                   || (identity.Guard is not null && !IsColor(identity.Guard)))
                                               || Sword.Identities.Select(identity => identity.Value).Distinct().Count() != Sword.Identities.Length
                                               || Sword.MaximumDepth is < 1 or > 10000 || Sword.TransitionsPerSecond is < 1 or > 48000
                                               || Sword.EntryFrames is < 1 or > 30
                                               || Sword.Phases is null || Sword.Phases.Length != 4 || Sword.Phases[0] != 0
                                               || !Sword.Phases.Order().SequenceEqual([0, 1, 2, 3]))
            {
                throw new InvalidDataException("Invalid sword pins, identities, colours, depth, timing or encoder phases.");
            }
            for (int index = 0; index < 4; index++)
            {
                int change = Sword.Phases[index] ^ Sword.Phases[(index + 1) % 4];
                if (change != 1 && change != 2)
                {
                    throw new InvalidDataException("Each encoder phase must change exactly one pin.");
                }
            }
        }
        if (Motion is not null && MotionSelect is null)
        {
            if (Motion is { Clock: { } clock, Data: { } data })
            {
                ValidateSignals([clock, data]);
            }
            _ = Motion.GetWiring();
        }
        if (Flip is { } flip)
        {
            ValidateSignals(flip.Contact);
            ValidateSignals(flip.Press);
            if (Finger is null || Motion is null || !AreTwoButtons(flip.Swap))
            {
                throw new InvalidDataException("A device that is turned over needs a finger accessory, a motion sensor and two buttons that change places.");
            }
        }
        if (Lean is { } lean)
        {
            lean.Validate();
            if (Motion is null || Finger is not null || Flip is not null)
            {
                throw new InvalidDataException("A device that is leaned needs a motion sensor and no finger accessory.");
            }
            if (lean.Swap is not { Length: 0 } && !AreTwoButtons(lean.Swap))
            {
                throw new InvalidDataException("A leaned device swaps either no buttons or two of its own.");
            }
            if (lean.AimButton is { } aim && (!Buttons.ContainsKey(aim) || Directions.Count != 4))
            {
                throw new InvalidDataException("A sword that is swung aims with one of its buttons and four directions.");
            }
        }
        if (Rotary is not null)
        {
            ValidateEncoder(Rotary);
        }
        if (Selector is not null)
        {
            ValidateSignals(Selector.Pins);
            if (string.IsNullOrWhiteSpace(Selector.Name) || !SelectorProfile.IsShape(Selector.Shape)
                || Selector.Pins.Length > 4
                || Selector.Pins.Any(pin => pin.Type is not ("gpio" or InputSignal.Wireless) || pin.Type != Selector.Pins[0].Type)
                || (Selector.Encoder is not null && Selector.Pins[0].Type != "gpio") || Selector.Choices is null
                || Selector.Choices.Length < 1 || Selector.Choices[0]?.Value != 0
                || Selector.Choices.Any(choice => string.IsNullOrWhiteSpace(choice.Name)
                                                        || choice.Value < 0 || choice.Value >= 1 << Selector.Pins.Length
                                                        || (choice.Detail is not null && string.IsNullOrWhiteSpace(choice.Detail))
                                                        || (choice.Color is not null && !IsColor(choice.Color))
                                                        || (choice.Shape is not null && !SelectorProfile.IsShape(choice.Shape)))
                || Selector.Choices.Select(choice => choice.Value).Distinct().Count() != Selector.Choices.Length
                || (Selector.ReleasedBy is { } button
                    && (Selector.Encoder is not null || Selector.Choices.Length != 2 || !Buttons.ContainsKey(button))))
            {
                throw new InvalidDataException("Invalid accessory identity contacts or choices.");
            }
            if (Selector.Encoder is { } encoder)
            {
                ValidateEncoder(encoder);
                if (encoder.MaximumPosition is null)
                {
                    throw new InvalidDataException("A sliding accessory requires bounded encoder travel.");
                }
            }
        }
        if (TrainLevers is { } levers)
        {
            ValidateSignals(levers.Brake);
            ValidateSignals(levers.Power);
            InputSignal[] contacts = [.. levers.Brake, .. levers.Power];
            if (Buttons.Count != 4 || levers.Brake.Length != 2 || levers.Power.Length != 2 || Directions.Count != 0
                || contacts.Any(pin => pin.Type != "gpio"))
            {
                throw new InvalidDataException("Brake and power require four buttons, two distinct GPIO contacts each and no joystick.");
            }
        }
        GearLever?.Validate();
        if (SteeringWheel && (!HasOnlySideDirections || Lean is not null))
        {
            throw new InvalidDataException("A steering wheel without a motion sensor closes the contacts of left and right only.");
        }
        if ((SteeringWheel || Lean?.WheelDegrees is not null)
            && Directions.Values.Any(signals => signals.Any(signal => signal.Type == InputSignal.Wireless)))
        {
            throw new InvalidDataException("A steering wheel closes contacts of its own board, not keys of a wireless handle.");
        }
        if (GearLever is not null && !SteeringWheel)
        {
            throw new InvalidDataException("A gear lever stands beside a steering wheel.");
        }
        WirelessHandle?.Validate();
        if (FootMat is { } mat)
        {
            mat.Validate();
            if (Directions.Count != 0)
            {
                throw new InvalidDataException("A foot mat takes the place of the directions.");
            }
        }
        if (Lever is { } lever)
        {
            ValidateSignals(lever.Left);
            ValidateSignals(lever.Right);
            if (lever.TravelDegrees is < 1 or > 90 || string.IsNullOrWhiteSpace(lever.LeftLabel)
                || string.IsNullOrWhiteSpace(lever.RightLabel) || Directions.Count != 0)
            {
                throw new InvalidDataException("Invalid lever travel, labels or competing directions.");
            }
        }
        if (Straw is { } straw)
        {
            ValidateSignals(straw.Left);
            ValidateSignals(straw.Right);
            ValidateSignals(straw.Push);
            if (Directions.Count != 0)
            {
                throw new InvalidDataException("A straw takes the place of the directions.");
            }
        }
        if (Link is { } link && (link.Timer is not ("A" or "B" or "C" or "D") || link.Level is < 1 or > 32767))
        {
            throw new InvalidDataException("A link needs a PWM timer A-D and a level of 1-32767.");
        }
        if (MotionContact is { } contact)
        {
            ValidateSignals(contact.Signals);
            if (contact.Signals.Any(signal => signal.Type != "gpio") || contact.PulsesPerSecond is < 1 or > 30)
            {
                throw new InvalidDataException("Invalid movement contacts or pulse rate.");
            }
        }
        BarcodeReader?.Validate();
        NfcReader?.Validate();
        if (NfcReader is not null && CardSlot is not null)
        {
            throw new InvalidDataException("A card slot and an NFC reader share the external SPI bus.");
        }
        if (TouchScreen is { } touch && (touch.Channels is null || touch.Channels.Length != 4
            || touch.Channels.Any(channel => channel is < 0 or > 15) || touch.Channels.Distinct().Count() != 4))
        {
            throw new InvalidDataException("A touch screen needs four distinct capacitive channels.");
        }
        if (new[] { TouchScreen is not null, FootMat is not null, TrainLevers is not null, GearLever is not null, Lever is not null, Straw is not null, Finger is not null, Sword is not null,
            Motion is not null && Flip is null, Rotary is not null,
            Selector is not null && (Lean is null || Selector.Encoder is not null) }.Count(value => value) > 1)
        {
            throw new InvalidDataException("This frontend supports one accessory controller per profile.");
        }
        if ((Finger is not null || Sword is not null) && Buttons.Count > 3)
        {
            throw new InvalidDataException("Finger and sword controls reserve the fourth input slot for their accessory.");
        }
        ValidateHelp();
        ValidatePins(family);
    }

    private bool HasOnlySideDirections => Directions.Count == 2 && Directions.ContainsKey("left");

    /// <summary>
    /// Checks that no two inputs drive one pin. Only the power key may be shared, by buttons and
    /// directions that each drive a pin of their own as well.
    /// </summary>
    private void ValidatePins(ChipFamily family)
    {
        var pins = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<InputSignal> allSignals = Buttons.Values.SelectMany(signals => signals)
            .Concat(Directions.Values.SelectMany(signals => signals));
        if (MotionContact is not null)
        {
            allSignals = allSignals.Concat(MotionContact.Signals);
        }
        if (Microphone is not null)
        {
            allSignals = allSignals.Concat(Microphone.Signals);
        }
        if (TrainLevers is not null)
        {
            allSignals = allSignals.Concat(TrainLevers.Brake).Concat(TrainLevers.Power);
        }
        if (GearLever is not null)
        {
            allSignals = allSignals.Concat(GearLever.Notches.SelectMany(notch => notch.Signals));
        }
        if (WirelessHandle is not null)
        {
            allSignals = allSignals.Append(WirelessHandle.Receiver);
        }
        if (FootMat is not null)
        {
            allSignals = allSignals.Concat(FootMat.Pads).Append(FootMat.Home);
        }
        if (Lever is not null)
        {
            allSignals = allSignals.Concat(Lever.Left).Concat(Lever.Right);
        }
        if (Straw is not null)
        {
            allSignals = allSignals.Concat(Straw.Left).Concat(Straw.Right).Concat(Straw.Push);
        }
        if (BarcodeReader is { } reader)
        {
            allSignals = allSignals.Append(reader.Signal);
            if (reader.Enable is { } enable)
            {
                allSignals = allSignals.Append(enable);
            }
        }
        if (NfcReader is { } nfc)
        {
            allSignals = allSignals.Append(nfc.ChipSelect).Append(nfc.Contact);
        }
        if (Display.SyncPin is { } syncPin)
        {
            allSignals = allSignals.Append(syncPin);
        }
        if (CardSlot is { } cardSlot)
        {
            allSignals = allSignals.Append(cardSlot.ChipSelect);
        }
        if (Finger is not null)
        {
            allSignals = allSignals.Concat(Finger.Contact).Concat(Finger.Directions.Values.SelectMany(signals => signals));
        }
        if (Sword is not null)
        {
            allSignals = allSignals.Concat(Sword.IdentityPins).Concat(Sword.EncoderPins);
        }
        if (Motion is { Clock: { } clock, Data: { } data })
        {
            allSignals = allSignals.Append(clock).Append(data);
        }
        if (Flip is not null)
        {
            allSignals = allSignals.Concat(Flip.Contact).Concat(Flip.Press);
        }
        if (Rotary is not null)
        {
            allSignals = allSignals.Concat(Rotary.Pins);
        }
        if (Selector is not null)
        {
            allSignals = allSignals.Concat(Selector.Pins);
            if (Selector.Encoder is { } encoder)
            {
                allSignals = allSignals.Concat(encoder.Pins);
            }
        }
        InputSignal[][] powerInputs = [.. PowerKeyInputs()];
        bool sharesPowerKey = powerInputs.Length > 1
            && powerInputs.All(signals => signals.Any(signal => signal.Type != "powerKey"))
            && allSignals.Count(signal => signal.Type == "powerKey") == powerInputs.Length;
        if (Eeprom is not null)
        {
            pins.Add($"{Eeprom.Port}:{Eeprom.Clock}");
            pins.Add($"{Eeprom.Port}:{Eeprom.Data}");
        }
        // The flash's image, not the profile, says which of the two pins selects it.
        PinProfile[] circuitPins =
        [
            .. family == ChipFamily.Gpl162xx && Cartridge == CartridgeFormat.Spi
                ? (PinProfile[])[new PinProfile { Port = "B", Bit = 3 }, new PinProfile { Port = "B", Bit = 4 }]
                : [],
            .. RomBankPins,
            .. RomAddressPins ? Enumerable.Range(10, 6).Select(bit => new PinProfile { Port = "D", Bit = bit }) : [],
            .. ChallengeChip?.Pins ?? [],
            .. CounterChip?.Pins ?? [],
            .. Blinker is null ? [] : (PinProfile[])[Blinker.Output, .. Blinker.Stops],
            .. MotionSelect is null ? [] : (PinProfile[])[MotionSelect],
            .. Link?.Infrared is { } infrared ? (PinProfile[])[infrared.Led, infrared.Receiver] : []
        ];
        foreach (PinProfile pin in circuitPins)
        {
            if (!pins.Add($"{pin.Port}:{pin.Bit}"))
            {
                throw new InvalidDataException($"More than one circuit uses '{pin.Port}:{pin.Bit}'.");
            }
        }
        foreach (InputSignal signal in allSignals)
        {
            if (signal.Type == InputSignal.Wireless && WirelessHandle is null)
            {
                throw new InvalidDataException("Wireless signals need a wireless handle to send them.");
            }
            if (family == ChipFamily.Gpl162xx && signal.Type != InputSignal.Wireless && (signal.Type != "gpio" || signal.Port![0] > 'D'))
            {
                throw new InvalidDataException("GPL162xx controls use GPIO ports A through D.");
            }
            if (signal.Type == "touch" && TouchScreen is not null)
            {
                throw new InvalidDataException("Touch channels belong to either the touch screen or single controls.");
            }
            string pin = signal.Type == "gpio" ? $"{signal.Port}:{signal.Bit}" : $"{signal.Type}:{signal.Bit}";
            if (!pins.Add(pin) && !(sharesPowerKey && signal.Type == "powerKey"))
            {
                throw new InvalidDataException($"More than one input drives '{pin}'.");
            }
        }
    }

    /// <summary>Checks that the family's machine can run the board: its cartridge type, storage and accessories.</summary>
    private void ValidateFamily(ChipFamily family)
    {
        if (!HasCompleteCircuits())
        {
            throw new InvalidDataException("A board's wiring cannot contain null; leave out what the board does not have.");
        }
        switch (family)
        {
            case ChipFamily.Gpl951xx:
                if (Cartridge is not (null or CartridgeFormat.Spi) || Eeprom is not null || RomBankPins.Length != 0 || Blinker is not null
                    || RomAddressPins || SwappedRomAddressLines.Length != 0 || InternalRom || ChallengeChip is not null || CounterChip is not null || ExternalRam != 0 || MotionSelect is not null
                    || Link?.Infrared is not null || Display is { FlippedVertically: true })
                {
                    throw new InvalidDataException("The GPL951xx model boots SPI cartridges and has no serial EEPROM, ROM pins, external RAM, oscillator, challenge chip, counter chip, flipped LCD or infrared link.");
                }
                break;
            case ChipFamily.Gpl162xx:
                // JSON may also give an enum's number.
                if (Cartridge is not { } cartridge || !Enum.IsDefined(cartridge))
                {
                    throw new InvalidDataException("A GPL162xx profile names its cartridge: nand, spi or rom.");
                }
                if (Cartridge == CartridgeFormat.Spi && (Motion is not null || Eeprom is not null))
                {
                    throw new InvalidDataException("A serial flash board uses its SPI bus for the flash and keeps progress there: it has no motion sensor or EEPROM.");
                }
                if (Eeprom is not null
                    && (Eeprom is not { Port: "A" or "B" or "C" or "D", Clock: >= 0 and < 16, Data: >= 0 and < 16 }
                        || Eeprom.Clock == Eeprom.Data || !SerialEeprom.IsSupportedSize(Eeprom.Size)))
                {
                    throw new InvalidDataException("A GPL162xx board's EEPROM needs two distinct pins of one port and holds 256, 512, 1024 or 2048 bytes.");
                }
                Eeprom?.ValidateFactoryContents();
                ValidateCircuits();
                if (CardSlot is not null || NfcReader is not null || Link is { Infrared: null } || Finger is not null
                    || MotionContact is not null || Microphone is not null || Selector?.Pins?.Any(pin => pin?.Type != InputSignal.Wireless) == true || Rotary is not null
                    || Lever is not null || Straw is not null || Sword is not null || TouchScreen is not null
                    || Display is not { Rotation: 0, SyncPin: null })
                {
                    throw new InvalidDataException("The GPL162xx model supports GPIO buttons, directions, a wireless handle, a foot mat, a motion sensor, a barcode reader and an infrared link only.");
                }
                if (Display.ExternalLcd && (Cartridge != CartridgeFormat.Spi || Display is not
                    { Width: IndexedLcdController.PanelHeight, Height: IndexedLcdController.PanelWidth, LcdBusWidth: 8 }))
                {
                    throw new InvalidDataException("A GPL162xx board's external LCD is 320 x 240 pixels on an 8-bit bus, next to a serial flash.");
                }
                if (Display is { ExternalLcd: false, FlippedVertically: true })
                {
                    throw new InvalidDataException("Only an external LCD can be flipped.");
                }
                if (Link is { Infrared.IsValid: false })
                {
                    throw new InvalidDataException("An infrared link needs two distinct pins of ports A through D.");
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(family));
        }
    }

    private bool AreTwoButtons(string[]? names)
    {
        return names is [{ } first, { } second] && first != second && Buttons.ContainsKey(first) && Buttons.ContainsKey(second);
    }

    // A #RRGGBB colour.
    private static bool IsColor(string text)
    {
        return text.Length == 7 && text[0] == '#' && !text.AsSpan(1).ContainsAnyExcept("0123456789abcdefABCDEF");
    }

    private static void ValidateEncoder(RotaryProfile encoder)
    {
        ValidateSignals(encoder.Pins);
        if (encoder.Pins.Length != 2 || encoder.Pins.Any(pin => pin.Type != "gpio")
            || encoder.TransitionsPerSecond is < 1 or > 48000
            || encoder.TransitionsPerDetent is < 1 or > 64 || encoder.DetentsPerRevolution is < 2 or > 60
            || encoder.DetentsPerSecond is < 1 or > 30
            || encoder.MaximumPosition is < 1 or > 10000 || encoder.EntryFrames is < 0 or > 30
            || encoder.Phases is null || encoder.Phases.Length != 4 || encoder.Phases[0] != 0
            || !encoder.Phases.Order().SequenceEqual([0, 1, 2, 3]))
        {
            throw new InvalidDataException("Invalid quadrature encoder pins, timing, travel or phases.");
        }
        for (int index = 0; index < 4; index++)
        {
            int change = encoder.Phases[index] ^ encoder.Phases[(index + 1) % 4];
            if (change != 1 && change != 2)
            {
                throw new InvalidDataException("Each encoder phase must change exactly one pin.");
            }
        }
    }

    internal static void ValidateSignals(InputSignal[]? signals)
    {
        if (signals is null || signals.Length == 0)
        {
            throw new InvalidDataException("An input must contain at least one signal.");
        }
        foreach (InputSignal? signal in signals)
        {
            if (signal is null)
            {
                throw new InvalidDataException("Input signals cannot be null.");
            }
            signal.Validate();
        }
    }

    private static bool IsButtonPlace(ControllerButton button)
    {
        return button is (>= ControllerButton.A and <= ControllerButton.Y) or ControllerButton.Select or (>= ControllerButton.Up and <= ControllerButton.Right);
    }
}
