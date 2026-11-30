// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.SaveMigration;

internal sealed record MigrationOptions(string Rom, string Save, string Output, string? Boot)
{
    public static MigrationOptions Parse(string[] arguments)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int index = 0; index < arguments.Length; index += 2)
        {
            string option = arguments[index];
            if (option is not ("--rom" or "--save" or "--output" or "--boot")
                || index + 1 >= arguments.Length || string.IsNullOrWhiteSpace(arguments[index + 1])
                || arguments[index + 1].StartsWith("--", StringComparison.Ordinal)
                || !values.TryAdd(option, arguments[index + 1]))
            {
                throw new ArgumentException($"Unknown, repeated or incomplete option '{option}'. Use --help for usage.");
            }
        }
        if (!values.TryGetValue("--rom", out string? rom) || !values.TryGetValue("--save", out string? save)
            || !values.TryGetValue("--output", out string? output))
        {
            throw new ArgumentException("--rom, --save and --output are required.");
        }
        return new MigrationOptions(rom, save, output, values.GetValueOrDefault("--boot"));
    }
}
