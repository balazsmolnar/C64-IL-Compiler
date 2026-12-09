using C64Lib;

namespace Beaconfall;

// What the pilot sees: the horizon and the ground markers, through a
// camera at the skimmer.
//
// Yaw is a real rotation of the world around the craft. Pitch and roll are
// done on the screen, as games of this kind traditionally do: pitch moves
// everything up or down (PitchPixels a byte angle), roll turns the picture
// around the view's centre. Perspective: a point Forward units ahead and
// Right units to the right is at Right * 160 / Forward pixels from the
// centre (a 90-degree view), through one division a point.
static class View
{
    const long CenterX = 160;
    const long CenterY = 84;            // the view is rows 0..167
    const long PitchPixels = 4;
    const long Focal = 160;

    // Ground markers: a grid of Spacing units, Radius cells around the
    // craft, aligned to the world (so they stay put as it moves). (A grid
    // centred ahead of the craft puts more markers in view, which is
    // slower: a visible marker costs far more than one culled.)
    const long Spacing = 64;
    const uint Radius = 3;
    const uint Side = 2 * Radius + 1;
    public const long Near = 24;        // nothing closer is drawn

    // The roll's rotation and the pitch's offset, for this frame.
    static long rollCos_, rollSin_, pitchOffset_;
    static bool rolled_;
    // A point turned into screen coordinates by ToScreen.
    static long sx_, sy_;
    // A point projected by Project.
    public static long ScreenX, ScreenY;

    // The horizon each buffer holds (index: the buffer), drawn outside the
    // LineList: it is the same line from frame to frame in level flight
    // and in a steady turn (the heading does not move it), and then it is
    // neither erased nor drawn again. Ground markers never touch it (they
    // are at least 2 pixels below it), but erasing a structure's line
    // could have cut a gap in it: then it is drawn again over itself.
    static ulong[] horizonX0, horizonX1;
    static uint[] horizonY0, horizonY1;
    static bool[] horizonShown;

    public static void Init()
    {
        horizonX0 = new ulong[2];
        horizonX1 = new ulong[2];
        horizonY0 = new uint[2];
        horizonY1 = new uint[2];
        horizonShown = new bool[2];
    }

    public static void Draw()
    {
        rolled_ = Flight.Roll != 0;
        rollCos_ = Trig.Cos((uint)Flight.Roll);
        rollSin_ = Trig.Sin((uint)Flight.Roll);
        pitchOffset_ = Flight.Pitch * PitchPixels;
        LineList.Begin();
        Horizon();
        Ground();
        Structures.Draw();
        LineList.End();
    }

    // (x, y) from the view's centre, with pitch and roll: into sx_, sy_.
    // Banked right, the world turns the other way: the right goes up.
    // (|x|, |y| up to 500: each product is shifted on its own.)
    static void ToScreen(long x, long y)
    {
        y += pitchOffset_;
        if (rolled_)
        {
            long rx = ((x * rollCos_) >> 6) + ((y * rollSin_) >> 6);
            y = ((y * rollCos_) >> 6) - ((x * rollSin_) >> 6);
            x = rx;
        }
        sx_ = CenterX + x;
        sy_ = CenterY + y;
    }

    // A point r units to the right, y below and f ahead of the craft (in
    // the craft's level frame) onto the screen: into ScreenX, ScreenY. False
    // when it is nearer than Near, or more than 2.5 times as far to the
    // side (or up or down) as ahead: off the screen by more than the
    // view's width, too far for the 16-bit arithmetic below.
    //
    // f, r and y are first scaled by the same power of two until f is
    // 128..255 (precise to a pixel at any distance); then 160 / f is
    // 40960 / f / 256. A point less than 1.25 times as far to the side as
    // ahead (all of the view, and more) times that is one unsigned
    // product; farther, it is worked out in two parts, its sixteens and the
    // rest, so neither product passes 16 bits.
    public static bool Project(long r, long y, long f)
    {
        if (f <= Near)
            return false;
        // -limit < r, y < limit: r + limit below twice limit, unsigned.
        long limit = f + f + (f >> 1);
        ulong span = (ulong)(limit + limit);
        if ((ulong)(r + limit) >= span || (ulong)(y + limit) >= span)
            return false;
        limit_ = limit;
        halvings_ = 0;
        doublings_ = 0;
        while (f >= 256)
        {
            f >>= 1;
            r >>= 1;
            y >>= 1;
            halvings_++;
        }
        while (f < 128)
        {
            f += f;
            r += r;
            y += y;
            doublings_++;
        }
        inverse_ = (long)(40960UL / (ulong)f);
        near_ = f + (f >> 2);
        nearSpan_ = (ulong)(near_ + near_);
        scaledR_ = (ulong)(r + near_) < nearSpan_ ? Scale1(r, inverse_) : Scale(r, inverse_);
        ToScreen(scaledR_, (ulong)(y + near_) < nearSpan_ ? Scale1(y, inverse_) : Scale(y, inverse_));
        ScreenX = sx_;
        ScreenY = sy_;
        return true;
    }

    // What the last Project worked out for its point, for ProjectAgain:
    // how f was brought to 128..255, the inverse, and the scaled r.
    static long inverse_, near_, limit_, scaledR_;
    static ulong nearSpan_;
    static uint halvings_, doublings_;

    // The point straight above or below the last one Project took (the same
    // r and f, at y): one division saved. False as Project would be.
    public static bool ProjectAgain(long y)
    {
        if ((ulong)(y + limit_) >= (ulong)(limit_ + limit_))
            return false;
        ToScreen(scaledR_, ScaleY(y));
        ScreenX = sx_;
        ScreenY = sy_;
        return true;
    }

    // y, scaled as the last Project scaled f, times its inverse.
    static long ScaleY(long y)
    {
        for (uint k = halvings_; k != 0; k--)
            y >>= 1;
        for (uint k = doublings_; k != 0; k--)
            y += y;
        return (ulong)(y + near_) < nearSpan_ ? Scale1(y, inverse_) : Scale(y, inverse_);
    }

    // v * inverse / 256, for |v| < 320 and inverse <= 320: the product of
    // the magnitudes is below 102400 / 2, so its half fits 16 bits unsigned.
    static long Scale1(long v, long inverse)
    {
        if (v >= 0)
            return (long)(((ulong)v * (ulong)(inverse >> 1)) >> 7);
        return -(long)(((ulong)(-v) * (ulong)(inverse >> 1)) >> 7);
    }

    // v * inverse / 256, for |v| < 640 and inverse <= 320.
    static long Scale(long v, long inverse)
    {
        return (((v >> 4) * inverse) >> 4) + (((v & 15) * inverse) >> 8);
    }

    // The line at infinity, through the point straight ahead (sx_, sy_)
    // and down to the right by sin/cos of the roll (cos is at least 45/64,
    // roll being at most 45 degrees). Clipped directly: its ends at the
    // view's left and right sides, and where an end is above or below the
    // view, where it crosses the top or bottom instead (one division each;
    // every product stays within 16 bits).
    static void Horizon()
    {
        ToScreen(0, 0);
        long cx = sx_, cy = sy_, cos = rollCos_, sin = rollSin_;
        if (sin == 0)
        {
            if (cy >= 0 && cy <= Clip.MaxY)
                ShowHorizon(0, (uint)cy, (ulong)Clip.MaxX, (uint)cy);
            else
                HideHorizon();
            return;
        }
        long y0 = cy + cx * sin / cos;
        long y1 = cy - (Clip.MaxX - cx) * sin / cos;
        if ((y0 < 0 && y1 < 0) || (y0 > Clip.MaxY && y1 > Clip.MaxY))
        {
            HideHorizon();
            return;
        }
        long x0 = 0, x1 = Clip.MaxX;
        if (y0 < 0 || y0 > Clip.MaxY)
        {
            y0 = y0 < 0 ? 0 : Clip.MaxY;
            x0 = cx + (cy - y0) * cos / sin;
        }
        if (y1 < 0 || y1 > Clip.MaxY)
        {
            y1 = y1 < 0 ? 0 : Clip.MaxY;
            x1 = cx + (cy - y1) * cos / sin;
        }
        if (x0 < 0) x0 = 0;
        if (x1 > Clip.MaxX) x1 = Clip.MaxX;
        if (x0 <= x1)
            ShowHorizon((ulong)x0, (uint)y0, (ulong)x1, (uint)y1);
        else
            HideHorizon();
    }

    // Puts the horizon into the buffer being drawn, unless it is there.
    static void ShowHorizon(ulong x0, uint y0, ulong x1, uint y1)
    {
        uint b = LineList.Buffer;
        if (LineList.Cleared)
            horizonShown[b] = false;
        if (horizonShown[b])
        {
            if (horizonX0[b] == x0 && horizonY0[b] == y0 && horizonX1[b] == x1 && horizonY1[b] == y1)
            {
                if (LineList.Touched)
                    C64.Screen.DrawLine(x0, y0, x1, y1);
                return;
            }
            C64.Screen.DrawLine(horizonX0[b], horizonY0[b], horizonX1[b], horizonY1[b], on: false);
        }
        horizonX0[b] = x0;
        horizonY0[b] = y0;
        horizonX1[b] = x1;
        horizonY1[b] = y1;
        horizonShown[b] = true;
        C64.Screen.DrawLine(x0, y0, x1, y1);
    }

    static void HideHorizon()
    {
        uint b = LineList.Buffer;
        if (LineList.Cleared)
            horizonShown[b] = false;
        if (horizonShown[b])
        {
            C64.Screen.DrawLine(horizonX0[b], horizonY0[b], horizonX1[b], horizonY1[b], on: false);
            horizonShown[b] = false;
        }
    }

    // The grid's south-west point, relative to the craft, turned by the
    // yaw once; every other point is that plus whole steps, and a step east
    // or north turned by the yaw is just (cos, sin) or (-sin, cos) units.
    // The roll is applied before the perspective division, where it is
    // linear too: across a row a point moves (cos, sin) * the roll's
    // (cos, sin) on the screen, rounded to whole units (at most 4 units off
    // by a row's end); each row starts exact. So a point costs additions,
    // and a visible one two products and a division, banked or not. (Each
    // product of the first point is shifted on its own: their sum could
    // pass 16 bits.)
    static void Ground()
    {
        long cos = Trig.Cos(Flight.Yaw), sin = Trig.Sin(Flight.Yaw);
        long dx = (long)((Flight.X & 0xFFC0) - Flight.X) - Radius * Spacing;
        long dz = (long)((Flight.Z & 0xFFC0) - Flight.Z) - Radius * Spacing;
        long rowRight = ((dx * cos) >> 6) - ((dz * sin) >> 6);
        long rowForward = ((dx * sin) >> 6) + ((dz * cos) >> 6);

        long c = rollCos_, s = rollSin_;
        // The height, turned by the roll (a quarter of it, so the product
        // fits).
        long quarter = Flight.Height >> 2;
        long heightAcross = (quarter * s) >> 4;
        long heightDown = (quarter * c) >> 4;
        if (!rolled_)
            heightDown = Flight.Height;
        long stepAcross = (cos * c + 32) >> 6;
        long stepDown = (cos * s + 32) >> 6;
        long twiceSin = sin + sin;
        // Where the pitch puts the view's centre (as ToScreen(0, 0)).
        ToScreen(0, 0);
        long centerX = sx_, centerY = sy_;

        // Forward changes by sin along a row: a row whose two ends are both
        // too near (or behind) has nothing to draw.
        long rowSpan = (long)(Side - 1) * sin;
        for (uint j = 0; j < Side; j++)
        {
            long forward = rowForward, right = rowRight;
            rowForward += cos;
            rowRight -= sin;
            if (forward <= Near && forward + rowSpan <= Near)
                continue;
            // (x, y): the point on the screen at x / forward and y /
            // forward of the focal length.
            long x = right, y = heightDown;
            if (rolled_)
            {
                x = ((right * c) >> 6) + heightAcross;
                y = heightDown - ((right * s) >> 6);
            }
            long twice = forward + forward;
            bool entered = false;
            for (uint i = 0; i < Side; i++)
            {
                // In front and not off either side: forward > Near and
                // -forward <= x < forward (x + forward below twice that,
                // unsigned). Along the row forward and x change linearly,
                // so those points are one stretch of it: past its end the
                // row is done. (Most of the grid is outside the view's 90
                // degrees.) Not above or below the view either: the same
                // for y (which also keeps the products below in range).
                if (forward <= Near || (ulong)(x + forward) >= (ulong)twice)
                {
                    if (entered)
                        break;
                }
                else
                {
                    entered = true;
                    if ((ulong)(y + forward) < (ulong)twice)
                    {
                        long scale = (long)(5120UL / (ulong)forward);       // 32 * Focal / forward
                        long px = centerX + ((x * scale) >> 5);
                        long py = centerY + ((y * scale) >> 5);
                        if (px >= 0 && px < Clip.MaxX && py >= 0 && py <= Clip.MaxY)
                            LineList.Add((ulong)px, (uint)py, (ulong)(px + 1), (uint)py);
                    }
                }
                forward += sin;
                twice += twiceSin;
                x += stepAcross;
                y -= stepDown;
            }
        }
    }
}
