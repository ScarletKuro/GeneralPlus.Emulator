// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>The player's own phone moves the device: what its sensor then feels, in milli-g.</summary>
public sealed class PhoneMotionTests
{
    private const string Leaned = "sumikko-friend";
    private const string Upright = "punirunes-punistarz";
    private const string Waved = "monster-ball-mecha-nage";

    // However far back the phone is held, that is the resting position; X points right, Y down and Z into the back.
    [Theory]
    [InlineData(10)]
    [InlineData(45)]
    [InlineData(70)]
    public void TheWayThePhoneIsHeldFirstIsTheRestingPosition(int back)
    {
        Board board = new(Leaned);
        board.Hold(back);
        board.Expect(0, -866, -500);
        board.Hold(90);
        board.Expect(0, 0, -1000);
        Assert.False(board.Inputs.TurnedOver);
    }

    [Fact]
    public void LeaningThePhoneLeansTheDeviceToTheSameSide()
    {
        Board board = new(Leaned);
        board.Hold(45);
        board.Hold(45, side: 45);
        (int x, int y, int z) = board.Felt();
        // As a held right direction, which feels -707 on X.
        Assert.InRange(x, -760, -500);
        Assert.True(y < -400 && z < -200);
        board.Hold(45, side: -45);
        Assert.InRange(board.Felt().X, 500, 760);
    }

    [Theory]
    [InlineData(Leaned, 866, -500)]
    [InlineData(Upright, -1000, 0)]
    public void AnUpsideDownPhoneTurnsTheDeviceOver(string profile, int y, int z)
    {
        Board board = new(profile);
        board.Hold(45);
        board.Hold(45, side: 180);
        board.Expect(0, y, z);
        Assert.True(board.Inputs.TurnedOver);
        // On its side it stays what it was.
        board.Hold(45, side: 95);
        Assert.True(board.Inputs.TurnedOver);
        board.Hold(45);
        Assert.False(board.Inputs.TurnedOver);
    }

    [Fact]
    public void AShakeIsFeltAsItIsAndDoesNotTurnTheDevice()
    {
        Board board = new(Upright);
        board.Hold(0);
        int strongest = 0;
        for (int reading = 0; reading < 60; reading++)
        {
            int push = reading / 4 % 2 == 0 ? 2000 : -2000;
            board.Inputs.FollowPhone(new PhoneMotion(push, 1000, 0, 0, 0, 0, 16));
            strongest = Math.Max(strongest, Math.Abs(board.Felt().X));
        }
        Assert.InRange(strongest, 1700, 2300);
        Assert.False(board.Inputs.TurnedOver);
    }

    // The gyroscope carries gravity through a turn before the accelerometer's estimate has settled.
    [Fact]
    public void AQuickTurnIsFollowedAtOnce()
    {
        Board board = new(Upright);
        board.Hold(0);
        for (int reading = 1; reading <= 10; reading++)
        {
            double angle = reading * Math.PI / 10;
            board.Inputs.FollowPhone(new PhoneMotion((int)(-1000 * Math.Sin(angle)), (int)(1000 * Math.Cos(angle)), 0, 0, 0, -900, 20));
        }
        Assert.InRange(board.Felt().Y, -1050, -900);
        Assert.InRange(board.Felt().X, -150, 150);
        Assert.True(board.Inputs.TurnedOver);
    }

    // Hosts pass on every reading: one of the way back, for the time of both, would turn the device over.
    [Theory]
    [InlineData(Leaned)]
    [InlineData(Upright)]
    public void AQuickTurnAndItsReturnDoNotTurnTheDeviceOver(string profile)
    {
        Board board = new(profile);
        board.Hold(0);
        (int x, int y, int z) = board.Felt();
        board.Inputs.FollowPhone(new PhoneMotion(1000, 0, 0, 0, 0, 900, 100));
        Assert.False(board.Inputs.TurnedOver);
        board.Inputs.FollowPhone(new PhoneMotion(0, 1000, 0, 0, 0, -900, 100));
        Assert.False(board.Inputs.TurnedOver);
        board.Expect(x, y, z);
    }

    // The ball lies in the hand with its screen up: gravity on X, the player's right on Y, away from them on Z.
    [Fact]
    public void ASlantedPhoneIsAWavedDeviceLyingFlat()
    {
        Board board = new(Waved);
        board.Hold(45);
        board.Expect(1000, 0, 0);
        board.Inputs.FollowPhone(new PhoneMotion(500, 707, 707, 0, 0, 0, 0));
        board.Expect(1000, 500, 0);
        // Pushed away along the slant of the picture, as seen: up and away.
        board.Inputs.FollowPhone(new PhoneMotion(0, 1707, 707, 0, 0, 0, 0));
        board.Expect(1707, 0, 707);
    }

    [Fact]
    public void ScreenControlsTakeOverWhileTheyLast()
    {
        Board board = new(Leaned);
        board.Hold(45);
        board.Inputs.SetDirection(2, true);
        board.Run(30);
        board.Reading(45, 0);
        board.Expect(0, 0, -1000);
        board.Inputs.SetDirection(2, false);
        board.Run(2);
        board.Expect(0, -866, -500);
        board.Inputs.Gesture(MotionGesture.Shake);
        board.Run(3);
        Assert.NotEqual(-866, board.Felt().Y);
        board.Run(60);
        board.Expect(0, -866, -500);
        // Between readings nothing interrupts compiled code.
        Assert.Null(board.Machine.SampleInputs);
    }

    // There the directions are the finger on the touchpad, which does not move the device.
    [Fact]
    public void RubbingTheTouchpadLeavesThePhonesTiltAlone()
    {
        Board board = new(Upright);
        board.Hold(0);
        board.Hold(0, side: -45);
        board.Expect(-707, 707, 0);
        board.Inputs.SetFingerContact(true);
        for (int direction = 0; direction < 4; direction++)
        {
            board.Inputs.SetDirection(direction, true);
            board.Run(2);
            board.Reading(0, -45);
            board.Expect(-707, 707, 0);
            board.Inputs.SetDirection(direction, false);
        }
        // The tilt bar still takes over.
        board.Inputs.SetTilt(0);
        board.Expect(-707, 707, 0);
        board.Inputs.SetTilt(100);
        board.Run(30);
        Assert.InRange(board.Felt().X, 100, 1000);
    }

    [Fact]
    public void StraighteningTakesTheCurrentHoldAndLettingGoReturnsToRest()
    {
        Board board = new(Leaned);
        board.Hold(60);
        board.Hold(20);
        Assert.NotEqual(-866, board.Felt().Y);
        board.Inputs.Apply(new InputCommand(InputActions.MotionPhone, 1));
        board.Hold(20);
        board.Expect(0, -866, -500);
        board.Hold(20, side: 180);
        board.Inputs.Apply(new InputCommand(InputActions.MotionPhone, 0));
        board.Run(2);
        board.Expect(0, -866, -500);
        Assert.False(board.Inputs.TurnedOver);
        Assert.Throws<ArgumentException>(() => board.Inputs.Apply(new InputCommand(InputActions.MotionPhone, 2)));
    }

    // The side buttons really are on the other side then, but the finger reaches the hard button.
    [Fact]
    public void AnUpsideDownPhoneKeepsItsButtonsAndMovesTheFinger()
    {
        Board board = new(Upright);
        board.Hold(45);
        board.Inputs.SetFingerContact(true);
        Assert.Equal(1 << 1, board.Machine.Buttons[1] & 0x6);
        board.Hold(45, side: 180);
        Assert.Equal(0, board.Machine.Buttons[1] & 0x6);
        board.Inputs.SetButton(0, true);
        Assert.Equal(1 << 1, board.Machine.Buttons[0] & 0x6);
        board.Inputs.SetFingerContact(true);
        Assert.Equal(1 << 2, board.Machine.Buttons[1] & 0x6);
        // Turned over on the screen as well, it is the right way up again.
        board.Inputs.Flip(true);
        board.Run(2);
        board.Inputs.SetFingerContact(true);
        Assert.Equal(1 << 1, board.Machine.Buttons[1] & 0x6);
        board.Expect(0, 1000, 0);
    }

    [Fact]
    public void ABoardWithoutAMotionSensorRefusesThePhone()
    {
        Board board = new("tamagotchi-smart");
        Assert.Throws<ArgumentException>(() => board.Inputs.FollowPhone(default));
    }

    private sealed class Board
    {
        private const int Tolerance = 25;

        public Board(string profile)
        {
            Machine = TestMachine.Create(profile);
            Inputs = new DeviceInputs(Machine, TestMachine.Controls(profile));
        }

        public Gpl951xx Machine { get; }

        public DeviceInputs Inputs { get; }

        /// <summary>Holds the phone still long enough to settle: leaned back, and turned clockwise as the player sees it.</summary>
        public void Hold(int back, int side = 0)
        {
            for (int reading = 0; reading < 200; reading++)
            {
                Reading(back, side);
            }
        }

        public void Reading(int back, int side)
        {
            double leaned = back * Math.PI / 180;
            double turned = side * Math.PI / 180;
            Inputs.FollowPhone(new PhoneMotion((int)Math.Round(-1000 * Math.Cos(leaned) * Math.Sin(turned)),
                (int)Math.Round(1000 * Math.Cos(leaned) * Math.Cos(turned)), (int)Math.Round(1000 * Math.Sin(leaned)), 0, 0, 0, 16));
        }

        public void Run(int frames)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                Machine.RunFrame();
            }
        }

        public (int X, int Y, int Z) Felt() => TestSensor.Acceleration(Machine);

        public void Expect(int x, int y, int z)
        {
            (int feltX, int feltY, int feltZ) = Felt();
            Assert.InRange(feltX, x - Tolerance, x + Tolerance);
            Assert.InRange(feltY, y - Tolerance, y + Tolerance);
            Assert.InRange(feltZ, z - Tolerance, z + Tolerance);
        }
    }
}
