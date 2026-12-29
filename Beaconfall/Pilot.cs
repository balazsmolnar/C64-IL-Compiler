using C64Lib;

namespace Beaconfall;

// Flies the skimmer by itself, for the demonstration that follows the title:
// fetches cores, lights beacons, shoots what gets in the way.
static class Pilot
{
    static uint goal_;

    // Where to, from here.
    static long dx_, dz_;

    static void Aim(long x, long z)
    {
        dx_ = x - Flight.X;
        dz_ = z - Flight.Z;
    }

    public static JoystickButtons Fly()
    {
        Choose();
        long wanted = goal_ < Structures.Beacons ? 95 : 45;
        Aim(Structures.OffX[goal_], Structures.OffZ[goal_]);
        // A moth in view comes first.
        for (uint i = 0; i < Moths.Max; i++)
            if (Moths.Kind[i] != Moths.None && Moths.Seen(i))
            {
                Aim(Moths.X[i], Moths.Z[i]);
                wanted = 125;
            }

        View.Turn(dx_, dz_);
        long right = View.Right, forward = View.Forward;
        long slack = 12 + (forward >> 4);
        JoystickButtons stick = 0;
        if (right > slack || forward < 0 && right >= 0)
            stick = JoystickButtons.Right;
        else if (right + slack < 0)
            stick = JoystickButtons.Left;
        if (Flight.Height < wanted - 8 && Flight.Pitch < 5)
            stick |= JoystickButtons.Down;
        else if (Flight.Height > wanted + 8 && Flight.Pitch > -5)
            stick |= JoystickButtons.Up;
        if (Moths.InSights() != Moths.Max)
            stick |= JoystickButtons.Fire;
        return stick;
    }

    // The nearest core; with two aboard, or none left out there, the nearest
    // dark beacon.
    static void Choose()
    {
        bool deliver = Game.Cargo >= 2 || Game.Cargo + Game.Burning == Structures.Cores;
        uint o = deliver ? 0 : Structures.FirstCore, end = o + 6;
        long nearest = 32767;
        for (; o < end; o++)
        {
            if (deliver ? Structures.Lit[o] : !Structures.Present[o])
                continue;
            Aim(Structures.OffX[o], Structures.OffZ[o]);
            long distance = (dx_ < 0 ? -dx_ : dx_) + (dz_ < 0 ? -dz_ : dz_);
            if (distance < nearest)
            {
                nearest = distance;
                goal_ = o;
            }
        }
    }
}
