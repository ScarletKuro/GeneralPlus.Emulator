// SPDX-License-Identifier: GPL-2.0-or-later
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>A snapshot must copy every field of every input model, also those added later.</summary>
public sealed class InputSnapshotTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static TheoryData<string> Profiles => [.. TestProfiles.Catalog.Profiles.Select(profile => profile.Id)];

    [Theory]
    [MemberData(nameof(Profiles))]
    public void EveryModelIsCopiedWholeAndSharesNothing(string id)
    {
        HandheldControls controls = TestProfiles.Catalog.Resolve(new RomImage([]), id);
        var inputs = new DeviceInputs(Machine(controls), controls);
        // Fields still at their defaults would match without being copied.
        Disturb(inputs);

        DeviceInputs copy = inputs.Capture().Resume(Machine(controls));

        Compare(inputs, copy, nameof(DeviceInputs));
    }

    [Fact]
    public void ASnapshotKeepsItsMomentWhileTheInputsGoOn()
    {
        HandheldControls controls = TestProfiles.Catalog.Resolve(new RomImage([]), "fuwatcho-uncho");
        IInputPins machine = Machine(controls);
        var inputs = new DeviceInputs(machine, controls);
        inputs.SetDirection(0, down: true);
        InputSnapshot snapshot = inputs.Capture();
        inputs.Release();
        inputs.SetDirection(1, down: true);
        ushort[] rightHeld = [.. machine.Buttons];

        IInputPins other = Machine(controls);
        DeviceInputs resumed = snapshot.Resume(other);
        resumed.SetDirection(1, down: true);

        Assert.NotEqual(rightHeld, other.Buttons);
        resumed.SetDirection(0, down: false);
        resumed.SetDirection(1, down: true);
        Assert.Equal(rightHeld, other.Buttons);
    }

    private static IInputPins Machine(HandheldControls controls)
    {
        if (controls.Family != ChipFamily.Gpl951xx)
        {
            return new PinsMachine();
        }
        var machine = new Gpl951xx(new byte[8192], new byte[0x100000]);
        controls.ConfigureHardware(machine);
        return machine;
    }

    /// <summary>A model with state of its own; wiring, card data and machines are shared on purpose.</summary>
    private static bool IsModel(Type type)
    {
        return type.Namespace == typeof(DeviceInputs).Namespace && type.Assembly == typeof(DeviceInputs).Assembly
            && !type.IsEnum && type != typeof(HandheldControls) && type.Name != "Mounting";
    }

    private static void Disturb(object model)
    {
        foreach (FieldInfo field in model.GetType().GetFields(Fields))
        {
            object? value = field.GetValue(model);
            switch (value)
            {
                case bool flag:
                    field.SetValue(model, !flag);
                    break;
                case int number:
                    field.SetValue(model, number + 1);
                    break;
                case ulong time:
                    field.SetValue(model, time + 1);
                    break;
                case float amount:
                    field.SetValue(model, amount + 1);
                    break;
                case bool[] flags:
                    flags[^1] = true;
                    break;
                case int[] numbers:
                    numbers[^1] = 1;
                    break;
                case Queue<int> queue:
                    queue.Enqueue(1);
                    break;
                case Queue<(int, int)> queue:
                    queue.Enqueue((1, 1));
                    break;
                case Queue<(int, bool, ulong)> queue:
                    queue.Enqueue((0, true, 1));
                    break;
                case null when field.FieldType == typeof(int?):
                    field.SetValue(model, 1);
                    break;
                case null when field.FieldType == typeof(FootMatMove?):
                    field.SetValue(model, FootMatMove.HopLeft);
                    break;
                case null when IsModel(field.FieldType) && field.FieldType.Name == "PhoneHold":
                    field.SetValue(model, Activator.CreateInstance(field.FieldType, 0));
                    break;
                case not null when IsModel(field.FieldType):
                    Disturb(value);
                    // A structure was disturbed as a boxed copy.
                    field.SetValue(model, value);
                    break;
            }
        }
    }

    private static void Compare(object expected, object actual, string path)
    {
        foreach (FieldInfo field in expected.GetType().GetFields(Fields))
        {
            string name = $"{path}.{field.Name}";
            object? before = field.GetValue(expected);
            object? after = field.GetValue(actual);
            if (before is null || after is null)
            {
                Assert.True(before is null && after is null, name);
            }
            else if (before is IMachine or Delegate)
            {
                Assert.False(ReferenceEquals(before, after), $"{name} belongs to the first machine.");
            }
            else if (IsModel(field.FieldType))
            {
                Assert.True(field.FieldType.IsValueType || !ReferenceEquals(before, after), $"{name} is shared.");
                Compare(before, after, name);
            }
            else if (before is ICollection items and not ITuple && IsState(items))
            {
                Assert.False(ReferenceEquals(before, after), $"{name} is shared.");
                Assert.Equal(items.Cast<object>(), ((ICollection)after).Cast<object>());
            }
            else
            {
                Assert.True(before.Equals(after), name);
            }
        }
    }

    private static bool IsState(ICollection items) => items is bool[] or int[] || items.GetType().Name.StartsWith("Queue", StringComparison.Ordinal);
}
