// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Input;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>Which key does what.</summary>
public sealed class KeyLayoutTests
{
    [Fact]
    public void AKeyInUseSwapsPlaces()
    {
        KeyLayout layout = KeyLayout.Default.With("KeyZ", PhysicalKey.X);

        Assert.Equal("KeyZ", layout.CodeFor(PhysicalKey.X));
        Assert.Equal("KeyX", layout.CodeFor(PhysicalKey.Z));
        Assert.Equal(2, layout.Changes.Count);
        Assert.Empty(layout.With("KeyX", PhysicalKey.X).Changes);
        Assert.Empty(KeyLayout.Default.With("KeyZ", PhysicalKey.Z).Changes);
    }

    [Fact]
    public void ChangesComeBackFromSettings()
    {
        KeyLayout layout = KeyLayout.Default.With("ArrowLeft", PhysicalKey.A).With("KeyZ", PhysicalKey.Digit1);
        KeyLayout restored = KeyLayout.From(layout.Changes);

        Assert.Equal("ArrowLeft", restored.CodeFor(PhysicalKey.A));
        // The function that had the key got the old one.
        Assert.Equal("KeyA", restored.CodeFor(PhysicalKey.ArrowLeft));
        // A digit chooses a sword or stick until it is given something else to do.
        Assert.Equal("KeyZ", restored.CodeFor(PhysicalKey.Digit1));
        Assert.Equal("Digit2", restored.CodeFor(PhysicalKey.Digit2));
    }

    [Theory]
    [InlineData("KeyZ", "Escape")]
    [InlineData("KeyZ", "NoSuchKey")]
    [InlineData("KeyZ", "99999")]
    [InlineData("KeyZ", "X")]
    [InlineData("NoSuchFunction", "Q")]
    public void SettingsThatMakeNoSenseLeaveTheDefaults(string code, string key)
    {
        Assert.Empty(KeyLayout.From(new Dictionary<string, string> { [code] = key }).Changes);
    }

    /// <summary>Settings from before the swing keys existed may use those keys for the directions.</summary>
    [Fact]
    public void ChosenKeysStayWhenALaterFunctionWantsThem()
    {
        var changes = new Dictionary<string, string>
        {
            ["ArrowUp"] = "W", ["ArrowLeft"] = "A", ["ArrowDown"] = "S", ["ArrowRight"] = "D", ["KeyZ"] = "ArrowLeft"
        };
        KeyLayout layout = KeyLayout.From(changes);

        Assert.All(changes, change => Assert.Equal(change.Key, layout.CodeFor(Enum.Parse<PhysicalKey>(change.Value))));
        Assert.Equal("KeyW", layout.CodeFor(PhysicalKey.ArrowUp));
        Assert.Equal("KeyA", layout.CodeFor(PhysicalKey.Z));
    }

    [Fact]
    public void KeysAreNamedAsPrinted()
    {
        KeyLayout layout = KeyLayout.Default.With("KeyZ", PhysicalKey.NumPad4).With("KeyX", PhysicalKey.ShiftLeft)
            .With("KeyC", PhysicalKey.Comma).With("KeyV", PhysicalKey.Enter);

        Assert.Equal("Num 4", layout.NameFor("KeyZ"));
        Assert.Equal("Left Shift", layout.NameFor("KeyX"));
        Assert.Equal(",", layout.NameFor("KeyC"));
        Assert.Equal("Enter", layout.NameFor("KeyV"));
        Assert.Equal("←→", layout.NamesFor("ArrowLeft", "ArrowRight"));
        Assert.Equal("A/→", layout.With("ArrowLeft", PhysicalKey.A).NamesFor("ArrowLeft", "ArrowRight"));
    }
}
