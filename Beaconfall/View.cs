using C64Lib;

namespace Beaconfall;

// What the pilot sees, through a camera at the skimmer. (The horizon itself
// is the lower edge of the sky's glow: Sky.)
//
// Yaw is a real rotation of the world around the craft. Pitch is done on
// the screen, as games of this kind traditionally do: it moves everything up
// or down (PitchPixels a byte angle). A bank turns the craft but does not
// tilt the picture: that would take four more products a point, and a
// slanted horizon.
//
// Perspective: a point Forward units ahead and Right units to the right is at
// Right * 160 / Forward pixels from the centre (a 90-degree view).
static class View
{
    const long CenterX = 160;
    const long PitchPixels = 4;

    // Ground markers: a grid of Spacing units, Radius cells around a point
    // Ahead of the craft (so most of it is in view), aligned to the world (so
    // they stay put as it moves).
    const long Spacing = 64;
    const uint Radius = 2;
    const long Ahead = 192;
    const uint Side = 2 * Radius + 1;
    public const long Near = 24;        // nothing closer is drawn

    // The row the horizon is on, and everything's height is measured from.
    static long centerY_;
    static uint sway_;

    public static void Draw()
    {
        Canvas.Ready();
        centerY_ = 84 + (long)Flight.Pitch * PitchPixels;    // the view is rows 0..167
        if (Flight.Shake != 0)
        {
            Flight.Shake--;
            sway_ ^= 1;
            centerY_ += sway_ == 0 ? -3 : 3;
        }
        Sky.HorizonRow = (uint)centerY_;
        Sky.Face(Flight.Heading);
        cos_ = Trig.Cos(Flight.Yaw);
        sin_ = Trig.Sin(Flight.Yaw);

        Canvas.Begin((uint)centerY_);
        Ground();
        Structures.Draw();
        Moths.Draw();
        Blasts.Draw();
        Gun.Draw();
        Canvas.End();
    }

    // The heading's, for the frame being drawn.
    static int cos_, sin_;

    // Where a point of the world is, seen from the craft: into Right and
    // Forward.
    public static long Right, Forward;

    public static void Turn(long dx, long dz)
    {
        Forward = FixedPoint.Scale128(dx, sin_) + FixedPoint.Scale128(dz, cos_);
        Right = FixedPoint.Scale128(dx, cos_) - FixedPoint.Scale128(dz, sin_);
    }

    // A point projected by Project.
    public static long ScreenX, ScreenY;

    // Where a point r units to the right, y below and f (over Near) ahead of
    // the craft is on the screen: into ScreenX, ScreenY.
    public static void Project(long r, long y, long f)
    {
        Perspective.Project(r, y, f);
        ScreenX = Perspective.X + CenterX;
        ScreenY = Perspective.Y + centerY_;
    }

    // Where the middle of something in the air is, that is drawn flat however
    // it is seen (its distance is left in Forward): into ScreenX, ScreenY.
    // False if it is out of view, or range units off or more.
    public static bool Middle(long x, long z, long height, long range)
    {
        x -= Flight.X;
        z -= Flight.Z;
        if (x > range || x < -range || z > range || z < -range)
            return false;
        Turn(x, z);
        long right = Right, forward = Forward;
        if (forward < -20)
            return false;
        if (forward < 40)
            Forward = forward = 40;     // right in our face
        if (right > forward || right + forward < 0)
            return false;
        Project(right, Flight.Height - height, forward);
        return true;
    }

    // How many pixels a length of r units is, f ahead.
    public static long Size(long r, long f)
    {
        Perspective.Project(r, 0, f);
        return Perspective.X;
    }

    // The grid's south-west point, relative to the craft, turned by the
    // yaw once; every other point is that plus whole steps, and a step east
    // or north turned by the yaw is just (cos, sin) or (-sin, cos) half
    // units.
    static void Ground()
    {
        int cos = cos_, sin = sin_;
        ulong x = (ulong)(Flight.X + FixedPoint.Scale128(Ahead, sin));
        ulong z = (ulong)(Flight.Z + FixedPoint.Scale128(Ahead, cos));
        long dx = (long)(x & 0xFFC0) - Flight.X - Radius * Spacing;
        long dz = (long)(z & 0xFFC0) - Flight.Z - Radius * Spacing;
        long rowRight = FixedPoint.Scale128(dx, cos) - FixedPoint.Scale128(dz, sin);
        long rowForward = FixedPoint.Scale128(dx, sin) + FixedPoint.Scale128(dz, cos);
        long east = cos >> 1, north = sin >> 1;
        long height = Flight.Height;

        for (uint j = 0; j < Side; j++)
        {
            long forward = rowForward, right = rowRight;
            rowForward += east;
            rowRight -= north;
            for (uint i = 0; i < Side; i++)
            {
                // In front, and neither off the sides nor below the view.
                if (forward > Near && right < forward && right + forward > 0 && height < forward)
                {
                    Perspective.Project(right, height, forward);
                    long y = Perspective.Y + centerY_;
                    if (y >= 0 && y <= Clip.MaxY)
                        Canvas.Dot((ulong)(Perspective.X + CenterX), (uint)y);
                }
                forward += north;
                right += east;
            }
        }
    }
}
