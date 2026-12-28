using C64Lib;

namespace Beaconfall;

// What the pilot sees: the horizon and the ground markers, through a
// camera at the skimmer.
//
// Yaw is a real rotation of the world around the craft. Pitch is done on
// the screen, as games of this kind traditionally do: it moves everything up
// or down (PitchPixels a byte angle). A bank turns the craft but does not
// tilt the picture: that would take four more products a point, and a
// slanted horizon.
//
// Perspective: a point Forward units ahead and Right units to the right is at
// Right * 160 / Forward pixels from the centre (a 90-degree view). Forward
// is brought to 128..255 by doubling or halving, and a table has its inverse.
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

    // 256 * 80 / f, for f = 128..255: times twice a coordinate, it is the
    // 160 / f of the perspective (see FixedPoint.Scale256).
    static readonly uint[] Inverse =
    {
        160, 159, 158, 156, 155, 154, 153, 152, 151, 149, 148, 147, 146, 145, 144, 143,
        142, 141, 140, 139, 138, 137, 137, 136, 135, 134, 133, 132, 131, 130, 130, 129,
        128, 127, 126, 126, 125, 124, 123, 123, 122, 121, 120, 120, 119, 118, 118, 117,
        116, 116, 115, 114, 114, 113, 113, 112, 111, 111, 110, 110, 109, 108, 108, 107,
        107, 106, 106, 105, 104, 104, 103, 103, 102, 102, 101, 101, 100, 100, 99, 99,
        98, 98, 98, 97, 97, 96, 96, 95, 95, 94, 94, 94, 93, 93, 92, 92,
        91, 91, 91, 90, 90, 89, 89, 89, 88, 88, 88, 87, 87, 86, 86, 86,
        85, 85, 85, 84, 84, 84, 83, 83, 83, 82, 82, 82, 81, 81, 81, 80,
    };

    // The row the horizon is on, and everything's height is measured from.
    static long centerY_;

    // The horizon each buffer holds (index: the buffer), if any.
    static uint[] horizonY_ = new uint[2];
    static bool[] horizonShown_ = new bool[2];

    public static void Draw()
    {
        centerY_ = 84 + (long)Flight.Pitch * PitchPixels;    // the view is rows 0..167
        EraseList.Begin();
        Horizon();
        Ground();
        Structures.Draw();
        EraseList.End();
    }

    // A point projected by Project.
    public static long ScreenX, ScreenY;

    // Where a point r units to the right, y below and f (over Near) ahead of
    // the craft is on the screen: into ScreenX, ScreenY.
    public static void Project(long r, long y, long f)
    {
        uint halvings = 0;
        while (f >= 256)
        {
            f >>= 1;
            halvings++;
        }
        uint near = (uint)f;
        while (near < 128)
        {
            near += near;
            r += r;
            y += y;
        }
        uint inverse = Inverse[near - 128];
        r = FixedPoint.Scale256(r + r, inverse);
        y = FixedPoint.Scale256(y + y, inverse);
        for (; halvings != 0; halvings--)
        {
            r >>= 1;
            y >>= 1;
        }
        ScreenX = r + CenterX;
        ScreenY = y + centerY_;
    }

    // A line right across, drawn every frame: Begin may have cut gaps in it.
    static void Horizon()
    {
        uint b = EraseList.Buffer;
        bool shown = centerY_ >= 0 && centerY_ <= Clip.MaxY;
        uint y = (uint)centerY_;
        if (horizonShown_[b] && (!shown || horizonY_[b] != y))
            C64.Screen.DrawLine(0, horizonY_[b], (ulong)Clip.MaxX, horizonY_[b], on: false);
        horizonShown_[b] = shown;
        horizonY_[b] = y;
        if (shown)
            C64.Screen.DrawLine(0, y, (ulong)Clip.MaxX, y);
    }

    // The grid's south-west point, relative to the craft, turned by the
    // yaw once; every other point is that plus whole steps, and a step east
    // or north turned by the yaw is just (cos, sin) or (-sin, cos) half
    // units.
    static void Ground()
    {
        int cos = Trig.Cos(Flight.Yaw), sin = Trig.Sin(Flight.Yaw);
        ulong x = Flight.X + (ulong)FixedPoint.Scale128(Ahead, sin);
        ulong z = Flight.Z + (ulong)FixedPoint.Scale128(Ahead, cos);
        long dx = (long)((x & 0xFFC0) - Flight.X) - Radius * Spacing;
        long dz = (long)((z & 0xFFC0) - Flight.Z) - Radius * Spacing;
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
                if (forward > Near && right < forward && -right < forward && height < forward)
                {
                    Project(right, height, forward);
                    if (ScreenY >= 0 && ScreenY <= Clip.MaxY)
                        EraseList.AddMarker((ulong)ScreenX, (uint)ScreenY);
                }
                forward += north;
                right += east;
            }
        }
    }
}
