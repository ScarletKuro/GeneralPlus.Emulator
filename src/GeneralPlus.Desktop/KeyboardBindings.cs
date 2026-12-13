// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Desktop;

internal sealed class KeyboardBindings
{
    private readonly Dictionary<Keys, List<string>> _actions = new();
    private readonly Dictionary<string, List<Keys>> _keys = new();

    public static KeyboardBindings Load(string path)
    {
        try
        {
            BindingConfiguration definition = ConfigurationJson.Read(path, DesktopJsonContext.Default.BindingConfiguration);
            if (definition.Keyboard is null || definition.Keyboard.Count == 0)
            {
                throw new InvalidDataException("Bindings must contain a keyboard action map.");
            }
            var result = new KeyboardBindings();
            foreach ((string action, string[] keys) in definition.Keyboard)
            {
                if (!ValidAction(action) || keys is null)
                {
                    throw new InvalidDataException($"Unknown or malformed input action '{action}'.");
                }
                var parsed = new List<Keys>();
                foreach (string key in keys)
                {
                    Keys combination = ParseKey(key);
                    if (!parsed.Contains(combination))
                    {
                        parsed.Add(combination);
                        if (!result._actions.TryGetValue(combination, out List<string>? actions))
                        {
                            actions = [];
                            result._actions.Add(combination, actions);
                        }
                        actions.Add(action);
                    }
                }
                result._keys.Add(action, parsed);
            }
            return result;
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or IOException)
        {
            throw new InvalidDataException($"Invalid bindings '{path}': {exception.Message}", exception);
        }
    }

    public IReadOnlyList<string> Actions(Keys key)
    {
        return _actions.TryGetValue(key, out List<string>? actions) ? actions : Array.Empty<string>();
    }

    public Keys FirstKey(string action)
    {
        return _keys.TryGetValue(action, out List<Keys>? keys) && keys.Count > 0 ? keys[0] : Keys.None;
    }

    public string Describe(string action)
    {
        if (!_keys.TryGetValue(action, out List<Keys>? keys) || keys.Count == 0)
        {
            return "Unbound";
        }
        var converter = new KeysConverter();
        return string.Join(" / ", keys.Select(key => converter.ConvertToInvariantString(key)));
    }

    private static bool ValidAction(string action)
    {
        if (action.StartsWith("button.", StringComparison.Ordinal))
        {
            string button = action[7..];
            return button.Length > 0 && button.All(char.IsAsciiLetterOrDigit);
        }
        return action is "finger.contact" or "direction.left" or "direction.right" or "direction.up" or "direction.down"
            or "microphone" or "sword.hold" or "sword.increase" or "sword.decrease"
            or "sword.select.1" or "sword.select.2" or "sword.select.3"
            or "motion.shake" or "motion.throw" or "motion.hold"
            or "selector.select.0" or "selector.select.1" or "selector.select.2" or "selector.select.3"
            or "app.pause" or "app.save" or "app.coldBoot" or "app.mute" or "app.openRom" or "app.exit";
    }

    private static Keys ParseKey(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidDataException("A key binding cannot be empty.");
        }
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        Keys modifiers = Keys.None;
        for (int index = 0; index < parts.Length - 1; index++)
        {
            modifiers |= parts[index].ToLowerInvariant() switch
            {
                "ctrl" or "control" => Keys.Control,
                "shift" => Keys.Shift,
                "alt" => Keys.Alt,
                _ => throw new InvalidDataException($"Unknown modifier in '{text}'.")
            };
        }
        if (!Enum.TryParse(parts[^1], true, out Keys key) || !Enum.IsDefined(key)
            || key == Keys.None || (key & Keys.KeyCode) != key || char.IsDigit(parts[^1][0]))
        {
            throw new InvalidDataException($"Unknown keyboard key '{text}'. Use a Keys name such as Z, Up or D1.");
        }
        return key | modifiers;
    }
}
