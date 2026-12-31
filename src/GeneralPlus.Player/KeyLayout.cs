// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Input;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>
/// Which key does what. The rest of the app knows a function by the code of its
/// default key (<see cref="KeyboardMap"/>); this maps the keys the player chose to those
/// codes. Keys are known by where they are, so the system's keyboard layout does not matter.
/// </summary>
internal sealed class KeyLayout
{
    private static readonly (string Code, string Name, PhysicalKey Default)[] Functions =
    [
        ("ArrowUp", "Up, decrease power", PhysicalKey.ArrowUp),
        ("ArrowDown", "Down, increase power", PhysicalKey.ArrowDown),
        ("ArrowLeft", "Left", PhysicalKey.ArrowLeft),
        ("ArrowRight", "Right", PhysicalKey.ArrowRight),
        ("KeyZ", "Button A", PhysicalKey.Z),
        ("KeyX", "Button B", PhysicalKey.X),
        ("KeyC", "Button C", PhysicalKey.C),
        ("KeyV", "Button D, touch sensor, sword", PhysicalKey.V),
        ("KeyB", "Microphone, shake", PhysicalKey.B),
        ("KeyR", "Hold to shake or spin", PhysicalKey.R),
        ("KeyN", "Throw", PhysicalKey.N),
        ("KeyJ", "Jump", PhysicalKey.J),
        ("KeyH", "Home", PhysicalKey.H),
        ("KeyQ", "Tilt left", PhysicalKey.Q),
        ("KeyE", "Tilt right", PhysicalKey.E),
        ("KeyF", "Turn over, lid", PhysicalKey.F),
        ("KeyW", "Swing up, ease brake", PhysicalKey.W),
        ("KeyA", "Swing left", PhysicalKey.A),
        ("KeyS", "Swing down, apply brake", PhysicalKey.S),
        ("KeyD", "Swing right", PhysicalKey.D),
        ("Space", "Pause", PhysicalKey.Space),
        ("KeyM", "Sound on or off", PhysicalKey.M),
    ];

    // These came later, so settings from before may already use their keys for something else.
    private static readonly string[] Later = ["KeyW", "KeyA", "KeyS", "KeyD", "KeyH"];

    private readonly Dictionary<string, PhysicalKey> _keys;

    private KeyLayout(Dictionary<string, PhysicalKey> keys)
    {
        _keys = keys;
    }

    /// <summary>The keys everything starts with.</summary>
    public static KeyLayout Default { get; } = new(Functions.ToDictionary(function => function.Code, function => function.Default));

    /// <summary>The functions a key can be chosen for, in the order to show them.</summary>
    public static IEnumerable<(string Code, string Name)> Choices => Functions.Select(function => (function.Code, function.Name));

    /// <summary>The keys that differ from the default, by function code, as settings keep them.</summary>
    public Dictionary<string, string> Changes => Functions.Where(function => _keys[function.Code] != function.Default)
        .ToDictionary(function => function.Code, function => _keys[function.Code].ToString());

    /// <summary>Whether a key may be chosen: not those the window itself needs.</summary>
    public static bool IsAllowed(PhysicalKey key)
    {
        return key is not (PhysicalKey.None or PhysicalKey.Escape or PhysicalKey.F1 or PhysicalKey.F11 or PhysicalKey.Tab
            or PhysicalKey.ControlLeft or PhysicalKey.ControlRight or PhysicalKey.AltLeft or PhysicalKey.AltRight
            or PhysicalKey.MetaLeft or PhysicalKey.MetaRight);
    }

    /// <summary>The layout settings describe. Entries that make no sense, as after editing by hand, leave the defaults.</summary>
    public static KeyLayout From(IReadOnlyDictionary<string, string> changes)
    {
        var keys = new Dictionary<string, PhysicalKey>(Default._keys);
        foreach ((string code, string name) in changes)
        {
            if (!keys.ContainsKey(code) || !Enum.TryParse(name, out PhysicalKey key) || !Enum.IsDefined(key) || !IsAllowed(key))
            {
                return Default;
            }
            keys[code] = key;
        }
        foreach (string code in Later.Where(code => !changes.ContainsKey(code)))
        {
            // As when a key is chosen for something else: the function gets the key that became free.
            while (changes.Keys.FirstOrDefault(other => keys[other] == keys[code]) is { } taker && Default._keys[taker] != keys[code])
            {
                keys[code] = Default._keys[taker];
            }
        }
        return keys.Values.Distinct().Count() == keys.Count ? new KeyLayout(keys) : Default;
    }

    /// <summary>This layout with another key for a function; a function that had that key takes the old one.</summary>
    public KeyLayout With(string code, PhysicalKey key)
    {
        var keys = new Dictionary<string, PhysicalKey>(_keys);
        if (_keys.FirstOrDefault(entry => entry.Value == key).Key is { } other)
        {
            keys[other] = _keys[code];
        }
        keys[code] = key;
        return new KeyLayout(keys);
    }

    /// <summary>The function code of a key, or null. Digits choose swords and sticks unless given another function.</summary>
    public string? CodeFor(PhysicalKey key)
    {
        return _keys.FirstOrDefault(entry => entry.Value == key).Key
            ?? (key is >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 ? key.ToString() : null);
    }

    /// <summary>What to call the key of a function, as printed on it.</summary>
    public string NameFor(string code)
    {
        if (!_keys.TryGetValue(code, out PhysicalKey key))
        {
            // The digits are fixed.
            return KeyboardMap.NameFor(code);
        }
        string name = key.ToString();
        return key switch
        {
            PhysicalKey.ArrowUp => "↑",
            PhysicalKey.ArrowDown => "↓",
            PhysicalKey.ArrowLeft => "←",
            PhysicalKey.ArrowRight => "→",
            PhysicalKey.Space => "Space",
            PhysicalKey.ShiftLeft => "Left Shift",
            PhysicalKey.ShiftRight => "Right Shift",
            _ when name.StartsWith("NumPad", StringComparison.Ordinal) => $"Num {name["NumPad".Length..]}",
            _ => key.ToQwertyKeySymbol() is { } symbol && !string.IsNullOrWhiteSpace(symbol) && !char.IsControl(symbol[0])
                ? symbol.ToUpperInvariant() : name
        };
    }

    /// <summary>The keys of several functions together, such as "←→" or "A/D".</summary>
    public string NamesFor(params string[] codes)
    {
        string[] names = [.. codes.Select(NameFor)];
        return string.Join(names.All(name => "←→↑↓".Contains(name)) ? "" : "/", names);
    }
}
