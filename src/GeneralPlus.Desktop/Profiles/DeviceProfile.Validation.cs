// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class DeviceProfile
{
    public void Validate()
    {
        if (Display is null || Display.Width is < 1 or > 640 || Display.Height is < 1 or > 480
            || Display.ExternalLcd && (Display.Width > 512 || Display.Height > 256) || Flash is null)
        {
            throw new InvalidDataException("Invalid display or flash chip configuration.");
        }
        if (Display.SyncPin is InputSignal sync)
        {
            sync.Validate();
            if (sync.Type != "gpio")
            {
                throw new InvalidDataException("Display synchronization requires a GPIO pin.");
            }
        }
        if (PortDefaults is null || PortDefaults.Keys.Any(port => port.Length != 1 || port[0] is < 'A' or > 'F'))
        {
            throw new InvalidDataException("Port defaults must use uppercase GPIO ports A through F.");
        }
        string[] directionNames = ["left", "right", "up", "down"];
        if (Directions is null || Directions.Count != 0 && (Directions.Count != 4
            || directionNames.Any(direction => !Directions.ContainsKey(direction)) || Finger is not null))
        {
            throw new InvalidDataException("Joystick directions must contain left, right, up and down, without a finger controller.");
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
        if (Labels is null || Labels.Any(label => !Buttons.ContainsKey(label.Key) || string.IsNullOrWhiteSpace(label.Value)))
        {
            throw new InvalidDataException("Labels must name existing buttons and contain text.");
        }
        if (RomSha1 is null || RomSha1.Any(hash => hash is null || hash.Length != 40 || !hash.All(Uri.IsHexDigit)))
        {
            throw new InvalidDataException("ROM fingerprints must be 40 hexadecimal SHA1 characters.");
        }
        if (Microphone is not null && Microphone.Level is null or 0)
        {
            throw new InvalidDataException("A microphone needs a nonzero signed 16-bit level.");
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
                || Sword.IdentityPins.Concat(Sword.EncoderPins).Any(signal => signal.Type != "gpio")
                || Sword.Identities is null || Sword.Identities.Length is < 1 or > 3
                || Sword.Identities.Any(identity => identity is null || string.IsNullOrWhiteSpace(identity.Name)
                    || identity.Value is < 1 or > 3)
                || Sword.Identities.Select(identity => identity.Value).Distinct().Count() != Sword.Identities.Length
                || Sword.MaximumDepth is < 1 or > 10000 || Sword.TransitionsPerSecond is < 1 or > 48000
                || Sword.EntryFrames is < 1 or > 30 || Sword.Phases is null
                || Sword.Phases.Length != 4 || Sword.Phases[0] != 0
                || !Sword.Phases.Order().SequenceEqual(new[] { 0, 1, 2, 3 }))
            {
                throw new InvalidDataException("Invalid sword pins, identities, depth, timing or encoder phases.");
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
        if (new[] { Finger is not null, Microphone is not null, Sword is not null }.Count(value => value) > 1)
        {
            throw new InvalidDataException("This frontend supports one accessory controller per profile.");
        }
        if ((Finger is not null || Sword is not null) && Buttons.Count > 3)
        {
            throw new InvalidDataException("Finger and sword controls reserve the fourth input slot for their accessory.");
        }
        var pins = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<InputSignal> allSignals = Buttons.Values.SelectMany(signals => signals)
            .Concat(Directions.Values.SelectMany(signals => signals));
        if (Display.SyncPin is InputSignal syncPin)
        {
            allSignals = allSignals.Append(syncPin);
        }
        if (Finger is not null)
        {
            allSignals = allSignals.Concat(Finger.Contact).Concat(Finger.Directions.Values.SelectMany(signals => signals));
        }
        if (Sword is not null)
        {
            allSignals = allSignals.Concat(Sword.IdentityPins).Concat(Sword.EncoderPins);
        }
        foreach (InputSignal signal in allSignals)
        {
            string pin = signal.Type == "powerKey" ? signal.Type : $"{signal.Port}:{signal.Bit}";
            if (!pins.Add(pin))
            {
                throw new InvalidDataException($"More than one input drives '{pin}'.");
            }
        }
    }

    private static void ValidateSignals(InputSignal[]? signals)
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
}
