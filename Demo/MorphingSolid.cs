using System;
using C64Lib;

namespace Demo;

// A wireframe solid that tumbles while it melts from one shape into the
// next: cube, ball, star, ring, and back to the cube.
//
// All four are the same cage of 32 points: four rings of 8 points around an
// axis, each point joined to the next on its ring and to the one below it
// on the next ring. A shape is only how wide each ring is and how high it
// sits, so melting one shape into another is sliding those few numbers from
// one to the other. A ring has two widths, one for its even points and one
// for the odd ones: a square's corners and the middles of its sides, or a
// star's tips and the notches between them.
//
// The lower two rings mirror the upper two, so every point has another
// exactly opposite: 8 points worked out give all 32 (see BuildPoints).
//
// Only the side facing the viewer is drawn: a line shows when one of the two
// faces it lies between does.
//
// Points are in half pixels, sines are 64 * sin, and perspective goes
// through a reciprocal table; the scales are chosen so that a point's products are
// brought back by 1/256, the cheapest shift there is on the 6502. Double
// buffered: each frame clears the box the solid had two frames ago.
static class MorphingSolid
{
    // The shapes, in pixels: width of the even points, width of the odd
    // points, height; for the top ring, then for the second one.
    const uint Shapes = 4;
    const uint ShapeSize = 6;
    static readonly uint[] Shape =
    {
        22, 16, 32,   45, 32, 32,       // cube: a small square on top, and the top's edge
        24, 24, 40,   43, 43, 16,       // ball
         0,  0, 28,   54, 16,  0,       // star: its raised middle, tips and notches
        26, 26, 10,   48, 48, 10,       // ring: its inner edge, its outer edge
    };

    // The shape on the screen: Shape's numbers in 1/128 pixels. Melting takes
    // 8 frames, so each frame adds 1/8 of the difference (Change).
    const long Pixel = 128;
    const uint MeltFrames = 8;
    const uint RestFrames = 5;
    static readonly long[] Now = new long[ShapeSize];
    static readonly long[] Change = new long[ShapeSize];
    static uint shape_, frame_;

    const uint Steps = 64;
    static readonly int[] Sin = new int[Steps];     // 64 * sin(2 pi i / 64)

    // Perspective: 128 * CamDist / d for a point d half pixels away, from
    // Nearest on (a point is at most 56 pixels from the center).
    const ulong CamDist = 2 * 160;
    const ulong Nearest = 2 * 102;
    const uint Distances = 233;
    static readonly uint[] Recip = new uint[Distances];

    // Point p of a ring at index ring * 8 + p, on the screen.
    const uint RingPoints = 8;
    const uint Opposite = RingPoints / 2;           // half way round
    const uint Points = 4 * RingPoints;
    static readonly uint[] SX = new uint[Points];
    static readonly uint[] SY = new uint[Points];

    // Whether the face below the line from point i to the next faces the
    // viewer, at index i + RingPoints. The rows before the first ring's and
    // after the last one's are for the solid's two flat ends, so every line
    // has a face on both sides.
    static readonly uint[] Facing = new uint[5 * RingPoints];

    static uint spin_, tilt_, roll_;
    // The rotated directions from the axis to points 0 to 3 of a ring.
    static readonly long[] DirX = new long[Opposite];
    static readonly long[] DirY = new long[Opposite];
    static readonly long[] DirZ = new long[Opposite];

    // A point is at most 60 pixels out on the screen.
    const long MinCenterX = 64;
    const long MaxCenterX = 190;
    const long MinCenterY = 64;
    const long MaxCenterY = 134;
    static long centerX_, centerY_, velX_, velY_;
    // This frame's box, and the two before it.
    static uint minX_, minY_, maxX_, maxY_;
    static uint oldMinX_, oldMinY_, oldMaxX_, oldMaxY_;
    static uint olderMinX_, olderMinY_, olderMaxX_, olderMaxY_;

    // Once: the tables.
    public static void Init()
    {
        for (uint i = 0; i <= Steps / 4; i++)
        {
            int value = (int)(64f * MathF.Sin(i * (2f * MathF.PI / Steps)) + 0.5f);
            Sin[i] = value;
            Sin[Steps / 2 - i] = value;
            Sin[Steps / 2 + i] = -value;
            if (i > 0)
                Sin[Steps - i] = -value;
        }
        for (uint i = 0; i < Distances; i++)
        {
            ulong d = Nearest + i;
            Recip[i] = (uint)((128UL * CamDist + d / 2) / d);
        }
    }

    // Every time it comes on (right after SetScreenMode, which clears both
    // buffers and shows buffer 0): the cube, nothing to erase yet.
    public static void Start()
    {
        shape_ = 0;
        frame_ = 0;
        for (uint i = 0; i < ShapeSize; i++)
            Now[i] = Shape[i] * Pixel;
        spin_ = 4;
        tilt_ = 6;
        roll_ = 0;
        centerX_ = 127;
        centerY_ = 100;
        velX_ = 2;
        velY_ = 1;
        minX_ = oldMinX_ = olderMinX_ = 127;
        maxX_ = oldMaxX_ = olderMaxX_ = 127;
        minY_ = oldMinY_ = olderMinY_ = 100;
        maxY_ = oldMaxY_ = olderMaxY_ = 100;
        C64.Screen.SetDrawBuffer(1);
    }

    public static void Step()
    {
        Melt();
        BuildPoints();
        FindBox();
        FindFacing();

        // The hidden buffer still holds the frame from two swaps ago.
        C64.Screen.DrawRectangle(olderMinX_, olderMinY_, olderMaxX_, olderMaxY_, filled: true, on: false);
        DrawCage();
        C64.Screen.SwapBuffers();

        olderMinX_ = oldMinX_; olderMinY_ = oldMinY_; olderMaxX_ = oldMaxX_; olderMaxY_ = oldMaxY_;
        oldMinX_ = minX_; oldMinY_ = minY_; oldMaxX_ = maxX_; oldMaxY_ = maxY_;
        Move();
    }

    // Rest at a shape for a while, then slide to the next one.
    static void Melt()
    {
        if (frame_ == RestFrames)
        {
            uint from = shape_ * ShapeSize;
            shape_ = (shape_ + 1) % Shapes;
            uint to = shape_ * ShapeSize;
            for (uint i = 0; i < ShapeSize; i++)
                Change[i] = ((long)Shape[to + i] - (long)Shape[from + i]) * (Pixel / MeltFrames);
        }
        if (frame_ >= RestFrames)
        {
            for (uint i = 0; i < ShapeSize; i++)
                Now[i] += Change[i];
        }
        frame_++;
        if (frame_ == RestFrames + MeltFrames)
            frame_ = 0;
    }

    static void Move()
    {
        spin_ = (spin_ + 1) & (Steps - 1);
        tilt_ = (tilt_ + 2) & (Steps - 1);
        roll_ = (roll_ + 1) & (Steps - 1);
        centerX_ += velX_;
        centerY_ += velY_;
        if (centerX_ > MaxCenterX || centerX_ < MinCenterX)
            velX_ = -velX_;
        if (centerY_ > MaxCenterY || centerY_ < MinCenterY)
            velY_ = -velY_;
    }

    static long Shift6(long value) => value >> 6;
    static long SinOf(uint step) => Sin[step & (Steps - 1)];
    static long CosOf(uint step) => Sin[(step + Steps / 4) & (Steps - 1)];

    // The axis and the directions from it, rotated: a spin about the axis (the
    // directions' angle), a tilt toward the viewer, a roll in the plane of
    // the screen. Then the points: out from the axis by the ring's width,
    // along it by the ring's height.
    static void BuildPoints()
    {
        long sinTilt = SinOf(tilt_), cosTilt = CosOf(tilt_);
        long sinRoll = SinOf(roll_), cosRoll = CosOf(roll_);
        long axisX = -Shift6(cosTilt * sinRoll);
        long axisY = Shift6(cosTilt * cosRoll);
        for (uint p = 0; p < Opposite; p++)
        {
            uint angle = spin_ + p * (Steps / RingPoints);
            long x = CosOf(angle), depth = SinOf(angle);
            long y = -Shift6(depth * sinTilt);
            DirX[p] = Shift6(x * cosRoll - y * sinRoll);
            DirY[p] = Shift6(x * sinRoll + y * cosRoll);
            DirZ[p] = Shift6(depth * cosTilt);
        }

        Ring(0, 3 * RingPoints, Now[0], Now[1], Now[2], axisX, axisY, sinTilt);
        Ring(RingPoints, 2 * RingPoints, Now[3], Now[4], Now[5], axisX, axisY, sinTilt);
    }

    // The points of a ring, from index upper on, and of the ring that mirrors
    // it, from index lower on.
    static void Ring(uint upper, uint lower, long evenWidth, long oddWidth, long height,
                     long axisX, long axisY, long axisZ)
    {
        // 1/8 pixels, times 64 * the direction, over 256: half pixels.
        height >>= 4;
        long upX = height * axisX >> 8, upY = height * axisY >> 8, upZ = height * axisZ >> 8;
        evenWidth >>= 4;
        oddWidth >>= 4;
        for (uint p = 0; p < Opposite; p++)
        {
            long width = (p & 1) == 0 ? evenWidth : oddWidth;
            long outX = width * DirX[p] >> 8, outY = width * DirY[p] >> 8, outZ = width * DirZ[p] >> 8;
            // Point p, the one half way round, and their opposites, which
            // are on the mirrored ring.
            Project(upper + p, upX + outX, upY + outY, upZ + outZ);
            Project(upper + p + Opposite, upX - outX, upY - outY, upZ - outZ);
            Project(lower + p, outX - upX, outY - upY, outZ - upZ);
            Project(lower + p + Opposite, -upX - outX, -upY - outY, -upZ - outZ);
        }
    }

    static void Project(uint point, long x, long y, long z)
    {
        uint scale = Recip[(uint)(z + (long)(CamDist - Nearest))];
        SX[point] = (uint)(centerX_ + (x * scale >> 8));
        SY[point] = (uint)(centerY_ - (y * scale >> 8));
    }

    static void FindBox()
    {
        minX_ = 255; minY_ = 255; maxX_ = 0; maxY_ = 0;
        for (uint i = 0; i < Points; i++)
        {
            uint x = SX[i], y = SY[i];
            if (x < minX_) minX_ = x;
            if (x > maxX_) maxX_ = x;
            if (y < minY_) minY_ = y;
            if (y > maxY_) maxY_ = y;
        }
    }

    // The next point on the same ring; after the last, its first.
    static uint Next(uint i) => (i & (RingPoints - 1)) == RingPoints - 1 ? i - (RingPoints - 1) : i + 1;

    static void FindFacing()
    {
        for (uint i = 0; i < Points - RingPoints; i++)
        {
            uint next = Next(i);
            Facing[i + RingPoints] = FacesViewer(i, next, next + RingPoints, i + RingPoints);
        }
        // The ends: every other point of the first ring and of the last one.
        uint top = FacesViewer(6, 4, 2, 0);
        uint bottom = FacesViewer(Points - 8, Points - 6, Points - 4, Points - 2);
        for (uint i = 0; i < RingPoints; i++)
        {
            Facing[i] = top;
            Facing[Points + i] = bottom;
        }
    }

    // 1 when the face with these corners faces the viewer, else 0: they run
    // clockwise on the screen then, as the cross product of the face's two
    // diagonals tells.
    static uint FacesViewer(uint a, uint b, uint c, uint d)
    {
        long x1 = (long)SX[c] - SX[a], y1 = (long)SY[c] - SY[a];
        long x2 = (long)SX[d] - SX[b], y2 = (long)SY[d] - SY[b];
        return x1 * y2 > y1 * x2 ? 1u : 0u;
    }

    static void DrawCage()
    {
        for (uint i = 0; i < Points; i++)
        {
            uint next = Next(i);
            uint below = i + RingPoints;
            if ((Facing[i] | Facing[below]) != 0)
                C64.Screen.DrawLine(SX[i], SY[i], SX[next], SY[next]);
            // From the next point down: between this face and the next one.
            if (below < Points && (Facing[below] | Facing[next + RingPoints]) != 0)
                C64.Screen.DrawLine(SX[next], SY[next], SX[next + RingPoints], SY[next + RingPoints]);
        }
    }
}
