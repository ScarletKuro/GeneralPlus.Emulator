// SPDX-License-Identifier: GPL-2.0-or-later

try
{
    if (args is ["--flash-input-tests" or "--device-input-tests"])
    {
        HardwareTests.Run();
        SoundTests.Run();
        HandheldControlsTests.Run();
        SwordInputTests.Run();
        AccessoryInputTests.Run();
        LeverInputTests.Run();
        ProfileTests.Run();
        return 0;
    }
    if (args is ["--sound-input-tests"])
    {
        SoundTests.Run();
        HandheldControlsTests.Run();
        return 0;
    }
    if (args.Length > 0 && args[0] == "--punirunes-session-test")
    {
        PunirunesSessionTests.Run(args[1..]);
        return 0;
    }
    if (args.Length > 0 && args[0] == "--punirunes-compare")
    {
        RomDifferentialTests.Run(args[1..], checkpoint: true, punirunes: true);
        return 0;
    }
    if (args.Length > 0 && args[0] == "--boot-checkpoint-compare")
    {
        BootCheckpointCompatibilityTests.Run(args[1..]);
        return 0;
    }
    if (args.Length > 0 && args[0] == "--independent-rom-test")
    {
        IndependentBootRomTests.Run(args[1..]);
        return 0;
    }
    if (args.Length > 0 && args[0] == "--rom-clock-compare")
    {
        ClockRomTests.Run(args[1..]);
        return 0;
    }
    if (args.Length > 0 && args[0] is "--rom-compare" or "--rom-resume-compare" or "--rom-lifecycle-compare" or "--rom-activity-compare")
    {
        RomDifferentialTests.Run(args[1..],
            checkpoint: args[0] != "--rom-compare",
            lifecycle: args[0] == "--rom-lifecycle-compare",
            activity: args[0] == "--rom-activity-compare");
        return 0;
    }

    RegressionTests.Run();
    HardwareTests.Run();
    TimingTests.Run();
    VideoTests.Run();
    SoundTests.Run();
    PersistenceTests.Run();
    IndependentBootTests.Run();
    HandheldControlsTests.Run();
    SwordInputTests.Run();
    AccessoryInputTests.Run();
    LeverInputTests.Run();
    ProfileTests.Run();
    if (args.Length is >= 1 and <= 6)
    {
        DifferentialTests.Run(args[0]);
        if (args.Length >= 2)
        {
            HardwareDifferentialTests.Run(args[1]);
        }
        else
        {
            Console.WriteLine("Hardware reference comparison skipped; pass a second fixture path to include it.");
        }

        if (args.Length >= 3)
        {
            TimingDifferentialTests.Run(args[2]);
        }
        else
        {
            Console.WriteLine("Timing reference comparison skipped; pass a third fixture path to include it.");
        }

        if (args.Length >= 4)
        {
            VideoDifferentialTests.Run(args[3]);
        }
        else
        {
            Console.WriteLine("Video reference comparison skipped; pass a fourth fixture path to include it.");
        }

        if (args.Length >= 5)
        {
            SoundDifferentialTests.Run(args[4]);
        }
        else
        {
            Console.WriteLine("Sound reference comparison skipped; pass a fifth fixture path to include it.");
        }

        if (args.Length == 6)
        {
            PersistenceDifferentialTests.Run(args[5]);
        }
        else
        {
            Console.WriteLine("Persistence reference comparison skipped; pass its oracle executable as a sixth argument.");
        }
    }
    else if (args.Length != 0)
    {
        throw new ArgumentException("Usage: GeneralPlus.Tests [cpu-fixtures.bin [hardware-fixtures.bin [timing-fixtures.bin [video-fixtures.bin [sound-fixtures.bin [persistence-oracle]]]]]]");
    }
    else
    {
        Console.WriteLine("Reference comparison skipped; pass a managed_reference fixture to run it.");
    }

    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
