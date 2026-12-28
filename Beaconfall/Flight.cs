using C64Lib;

namespace Beaconfall;

// The skimmer. The world is 65536 x 65536 units (x east, z north, ulong
// wrapping around), the ground is at height 0. Yaw is a byte angle (0 =
// north, 64 = east), roll and pitch are small signed byte angles.
//
// Joystick 2: left/right banks, which turns the craft (the picture stays
// level, see View), up pushes
// the nose down, down pulls it up; with fire held, up/down is the throttle.
// Released, the stick lets roll and pitch settle back to level.
static class Flight
{
    public static ulong X, Z;
    public static long Height;          // eye height above the ground
    public static uint Yaw;
    public static int Roll;             // + banks right
    public static int Pitch;            // + nose up
    public static long Speed;           // units a frame

    const int MaxRoll = 32;             // 45 degrees
    const int MaxPitch = 20;            // 28 degrees
    const long MaxSpeed = 16;
    const long MinHeight = 6;           // sitting on the ground
    const long MaxHeight = 2000;

    // Yaw in 1/256ths of a byte angle; the fractions of the moves (0..127
    // 128ths) carried over to the next frame.
    static ulong yawFine_;
    static long fracX_, fracZ_, fracH_;

    public static void Init()
    {
        X = 32768;
        Z = 32768;
        Height = 80;
        Yaw = 0;
        yawFine_ = 0;
        Roll = 0;
        Pitch = 0;
        Speed = 6;
    }

    public static void Step()
    {
        JoystickButtons stick = C64.Joysticks.Joystick2.Pressed;
        bool left = (stick & JoystickButtons.Left) != 0;
        bool right = (stick & JoystickButtons.Right) != 0;
#if BANKED
        // A build for measuring a turn (dotnet build -p:DefineConstants=BANKED):
        // the stick held right.
        right = true;
#endif
        bool up = (stick & JoystickButtons.Up) != 0;
        bool down = (stick & JoystickButtons.Down) != 0;
        bool fire = (stick & JoystickButtons.Fire) != 0;

        if (left && Roll > -MaxRoll)
            Roll -= 2;
        else if (right && Roll < MaxRoll)
            Roll += 2;
        else if (!left && !right)
            Roll = Settle(Roll, 2);

        if (fire)
        {
            if (up && Speed < MaxSpeed)
                Speed++;
            else if (down && Speed > 0)
                Speed--;
            Pitch = Settle(Pitch, 1);
        }
        else if (down && Pitch < MaxPitch)
            Pitch++;
        else if (up && Pitch > -MaxPitch)
            Pitch--;
        else if (!up && !down)
            Pitch = Settle(Pitch, 1);

        // The bank turns: 4 byte angles a frame at full bank.
        yawFine_ = (ulong)((long)yawFine_ + (long)Roll * 32);
        Yaw = (uint)(yawFine_ >> 8);

        // Forward along the heading, up along the pitch.
        fracX_ += Speed * Trig.Sin(Yaw);
        fracZ_ += Speed * Trig.Cos(Yaw);
        fracH_ += Speed * Trig.Sin((uint)Pitch);
        X = (ulong)((long)X + (fracX_ >> 7));
        Z = (ulong)((long)Z + (fracZ_ >> 7));
        Height += fracH_ >> 7;
        fracX_ &= 127;
        fracZ_ &= 127;
        fracH_ &= 127;

        if (Height < MinHeight)
        {
            Height = MinHeight;
            if (Pitch < 0)
                Pitch = 0;
        }
        else if (Height > MaxHeight)
            Height = MaxHeight;
    }

    // One step of value toward 0.
    static int Settle(int value, int step)
    {
        if (value > step)
            return value - step;
        if (value < -step)
            return value + step;
        return 0;
    }
}
