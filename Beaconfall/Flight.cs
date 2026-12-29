using C64Lib;

namespace Beaconfall;

// The skimmer. Places are in units from the centre of the map (x east, z
// north), the ground is at height 0. Yaw is a byte angle (0 =
// north, 64 = east), roll and pitch are small signed byte angles.
//
// Left/right banks, which turns the craft (the picture stays level, see
// View), up pushes the nose down, down pulls it up. Released, the stick lets
// roll and pitch settle back to level. There is no throttle: she cruises,
// eases off in a turn, and an arch flown through throws her forward.
static class Flight
{
    public static long X, Z;
    public static long Height;          // eye height above the ground
    public static uint Yaw;
    public static ulong Heading;        // the same in 256ths
    public static int Roll;             // + banks right
    public static int Pitch;            // + nose up
    public static uint Boost;           // ticks of it left
    public static uint Shake;           // of the picture: frames left

    const int MaxRoll = 32;
    const int MaxPitch = 16;            // 22 degrees
    const long MinHeight = 14;          // skimming the ground
    const long MaxHeight = 500;
    // In quarter units a tick (50 a second).
    const uint Cruise = 18;
    const uint Fast = 34;
    static uint speed_;

    // The fractions of the moves (0..127 128ths) carried over to the next
    // frame.
    static long fracX_, fracZ_, fracH_;

    public static void Init()
    {
        X = 0;
        Z = 0;
        Height = 60;
        Turn(0);
        Roll = 0;
        Pitch = 0;
        Boost = 0;
        Shake = 0;
        speed_ = Cruise;
    }

    public static void Turn(ulong heading)
    {
        Heading = heading;
        Yaw = (uint)(heading >> 8);
    }

    public static void Step(JoystickButtons stick, uint ticks)
    {
        bool left = (stick & JoystickButtons.Left) != 0;
        bool right = (stick & JoystickButtons.Right) != 0;
        bool up = (stick & JoystickButtons.Up) != 0;
        bool down = (stick & JoystickButtons.Down) != 0;

        int step = (int)((ticks + 1) >> 1);
        if (left)
            Roll = Toward(Roll, -MaxRoll, step + step);
        else if (right)
            Roll = Toward(Roll, MaxRoll, step + step);
        else
            Roll = Toward(Roll, 0, step + step);
        if (down)
            Pitch = Toward(Pitch, MaxPitch, step);
        else if (up)
            Pitch = Toward(Pitch, -MaxPitch, step);
        else
            Pitch = Toward(Pitch, 0, step);

        // The bank turns: a full turn in six seconds at full bank.
        Turn((ulong)((long)Heading + (long)Roll * 7 * (long)ticks));

        uint wanted = Roll > 20 || Roll < -20 ? Cruise - 4 : Cruise;
        if (Boost > ticks)
        {
            Boost -= ticks;
            wanted = Fast;
        }
        else
            Boost = 0;
        if (speed_ < wanted)
            speed_ += 2;
        else if (speed_ > wanted)
            speed_--;

        // Forward along the heading, up along the pitch.
        long distance = (long)(speed_ * (ulong)ticks >> 2);
        fracX_ += distance * Trig.Sin(Yaw);
        fracZ_ += distance * Trig.Cos(Yaw);
        fracH_ += distance * Trig.Sin((uint)Pitch);
        X += fracX_ >> 7;
        Z += fracZ_ >> 7;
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

    // One step of value toward a goal.
    static int Toward(int value, int goal, int step)
    {
        if (value < goal)
        {
            value += step;
            return value > goal ? goal : value;
        }
        value -= step;
        return value < goal ? goal : value;
    }
}
