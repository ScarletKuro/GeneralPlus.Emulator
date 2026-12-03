// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.SaveMigration;

internal static class Program
{
    private static int Main(string[] arguments)
    {
        if (arguments.Length == 0 || arguments.Contains("--help"))
        {
            Console.WriteLine("Usage: GeneralPlus.SaveMigration --rom ROM --save OLD.sav --output NEW.sav [--boot BIOS]");
            Console.WriteLine("Converts a legacy save or a version 1 (Brotli) container into the current format.");
            Console.WriteLine("Keep optional .rtc, .clock and .resume files beside OLD.sav.");
            Console.WriteLine("Omit --boot for independent mode. Existing output and source files are never overwritten.");
            return arguments.Length == 0 ? 1 : 0;
        }
        try
        {
            MigrationOptions options = MigrationOptions.Parse(arguments);
            if (File.Exists(options.Save) && Version1Container.Matches(options.Save))
            {
                Version1Container.Convert(options.Rom, options.Save, options.Output);
            }
            else
            {
                LegacySaveMigration.Migrate(options.Rom, options.Save, options.Output, options.Boot);
            }
            Console.WriteLine($"Migrated save: {Path.GetFullPath(options.Output)} ({new FileInfo(options.Output).Length:N0} bytes)");
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or InvalidDataException or NotSupportedException)
        {
            Console.Error.WriteLine("Migration failed: " + exception.Message);
            return 1;
        }
    }
}
