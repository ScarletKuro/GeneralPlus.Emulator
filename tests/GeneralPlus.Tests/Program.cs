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
    if (args.Length > 0 && args[0] == "--independent-rom-test")
    {
        IndependentBootRomTests.Run(args[1..]);
        return 0;
    }
    if (args.Length != 0)
    {
        throw new ArgumentException("Usage: GeneralPlus.Tests [--flash-input-tests | --sound-input-tests | --punirunes-session-test GAME SAVE_BUNDLE [BOOT_ROM] | --independent-rom-test GAME_ROM GRASS_INPUT.csv]");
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
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
