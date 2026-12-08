using System;
using C64Lib;

namespace Demo;

// A wireframe globe spinning about its own axis, which is tilted toward the
// viewer: 5 latitude rings (+-60, +-30 degrees and the equator, 12 segments
// each) and 6 meridians from pole to pole, inside an outline. Only the half
// facing the viewer is drawn (a segment whose middle faces away is left
// out). It bounces around the screen like the cube.
//
// Spinning about the axis never changes a ring's shape, only where its
// points are on it, so every point's screen position at every one of the 48
// spin steps is worked out once at start-up (Build), relative to the
// globe's box (so moving it is one add per coordinate), and so is whether
// each segment faces the viewer: a frame is table lookups and DrawLine
// calls. A ring's 12 points are 4 steps apart, so the table index of point
// j at spin s is ring * 48 + (4j + s) mod 48: 5 * 48 = 240 entries, inside an array's 255
// bytes.
//
// Orthographic projection (a sphere looks right without perspective), in
// integers: sines are 64 * sin, and a signed value is scaled down by adding
// a bias, shifting it as a ulong and taking the bias off (long is 16-bit
// and signed here, and >> on it shifts logically).
//
// Each frame clears the box the globe had two frames ago (the hidden buffer
// still holds that frame) and draws the outline again: a filled
// rectangle is the cheapest clear (a filled circle, which would leave a
// never-erased outline alone, sets up a span for each of its rows), and a
// hi-res outline is cheap to draw.
static class RotatingSphere
{
    const uint Steps = 48;          // spin steps a turn (7.5 degrees each)
    const uint Points = 12;         // points around a ring, 4 steps apart
    const uint Spacing = Steps / Points;
    const uint Rings = 5;
    const uint Meridians = 6;       // every other ring point
    const long Radius = 40;         // pixels
    const uint Size = 2 * (uint)Radius;
    // Where the center may go: x stays below 256, so a coordinate is one
    // byte (and the line routine takes its 8-bit path).
    const long MinCenterX = Radius + 4;
    const long MaxCenterX = 250 - Radius;
    const long MinCenterY = Radius + 4;
    const long MaxCenterY = 195 - Radius;
    const long CosTilt = 58;        // 64 * cos 25 degrees
    const long SinTilt = 27;        // 64 * sin 25 degrees

    // The tables below are built when the globe's turn starts and dropped
    // when it ends (the demos' tables would not all fit in the heap at
    // once; an array nothing refers to any more is freed).
    // 64 * sin(2 pi t / 48).
    static int[] Sin;
    // 64 * cos and 64 * sin of each ring's latitude, north to south.
    static readonly int[] RingCos = { 32, 55, 64, 55, 32 };
    static readonly int[] RingSin = { 55, 32, 0, -32, -55 };

    // Ring point (ring, step) at index ring * 48 + step: its position in the
    // globe's box (0..Size) and its depth (half of 64 * z, toward the
    // viewer positive).
    static uint[] PointX;
    static uint[] PointY;
    static int[] PointZ;            // only while Build runs
    // Which segments from ring point (ring, step) face the viewer: to the
    // next point on its ring, down its meridian (to the next ring, or the
    // south pole from the last ring), and up to the north pole (first ring).
    static uint[] Visible;
    const uint RingBit = 1, DownBit = 2, NorthBit = 4;
    static uint northX_, northY_, southX_, southY_;
    static int northZ_, southZ_;

    static uint spin_;

    // The center moves and bounces; left_/top_ is this frame's box corner,
    // the old ones the two frames before it.
    static long centerX_, centerY_, velX_, velY_;
    static uint left_, top_, oldLeft_, oldTop_, olderLeft_, olderTop_;

    // Every time the globe comes on (right after SetScreenMode, which clears
    // both buffers and shows buffer 0): its tables, its starting position.
    public static void Start()
    {
        Build();
        centerX_ = 128;
        centerY_ = 100;
        velX_ = 3;
        velY_ = 2;
        left_ = oldLeft_ = olderLeft_ = (uint)(centerX_ - Radius);
        top_ = oldTop_ = olderTop_ = (uint)(centerY_ - Radius);
        // Buffer 0 is shown; draw into buffer 1 (see Program.cs).
        C64.Screen.SetDrawBuffer(1);
    }

    static long Shift6(long value) => (long)((ulong)(value + 32768) >> 6) - 512;
    static long Shift7(long value) => (long)((ulong)(value + 32768) >> 7) - 256;

    // When its turn ends.
    public static void End()
    {
        Sin = null;
        PointX = null;
        PointY = null;
        Visible = null;
    }

    static void Build()
    {
        Sin = new int[Steps];
        PointX = new uint[Rings * Steps];
        PointY = new uint[Rings * Steps];
        PointZ = new int[Rings * Steps];
        Visible = new uint[Rings * Steps];
        // A quarter wave through the ROM, the rest mirrored.
        for (uint i = 0; i <= Steps / 4; i++)
        {
            int value = (int)(64f * MathF.Sin(i * (2f * MathF.PI / Steps)) + 0.5f);
            Sin[i] = value;
            Sin[Steps / 2 - i] = value;
            Sin[Steps / 2 + i] = -value;
            if (i > 0)
                Sin[Steps - i] = -value;
        }

        uint index = 0;
        for (uint ring = 0; ring < Rings; ring++)
        {
            long ringCos = RingCos[ring];
            long y = RingSin[ring];
            for (uint step = 0; step < Steps; step++)
            {
                long x = Shift6(ringCos * Sin[step]);
                long z = Shift6(ringCos * Sin[(step + Steps / 4) % Steps]);
                Project(x, y, z);
                PointX[index] = lastX_;
                PointY[index] = lastY_;
                PointZ[index] = lastZ_;
                index++;
            }
        }
        Project(0, 64, 0);
        northX_ = lastX_; northY_ = lastY_; northZ_ = lastZ_;
        Project(0, -64, 0);
        southX_ = lastX_; southY_ = lastY_; southZ_ = lastZ_;

        index = 0;
        for (uint ring = 0; ring < Rings; ring++)
        {
            for (uint step = 0; step < Steps; step++)
            {
                uint flags = 0;
                long z = PointZ[index];
                if (z + PointZ[ring * Steps + (step + Spacing) % Steps] >= 0)
                    flags |= RingBit;
                if (z + (ring + 1 < Rings ? PointZ[index + Steps] : southZ_) >= 0)
                    flags |= DownBit;
                if (ring == 0 && z + northZ_ >= 0)
                    flags |= NorthBit;
                Visible[index] = flags;
                index++;
            }
        }
        PointZ = null;
    }

    static uint lastX_, lastY_;
    static int lastZ_;

    // Tilts the point (x, y, z), each 64 * the unit-sphere coordinate, about
    // the screen's x axis and projects it into lastX_/lastY_/lastZ_.
    static void Project(long x, long y, long z)
    {
        long tiltedY = Shift6(y * CosTilt - z * SinTilt);
        long tiltedZ = y * SinTilt + z * CosTilt;
        lastX_ = (uint)(Radius + Shift6(Radius * x));
        lastY_ = (uint)(Radius - Shift6(Radius * tiltedY));
        lastZ_ = (int)Shift7(tiltedZ);
    }

    public static void Step()
    {
        // The hidden buffer still holds the frame from two swaps ago.
        C64.Screen.DrawRectangle(olderLeft_, olderTop_, olderLeft_ + Size, olderTop_ + Size, filled: true, on: false);
        C64.Screen.DrawCircle(left_ + (uint)Radius, top_ + (uint)Radius, (ulong)Radius);
        DrawRings();
        DrawMeridians();
        C64.Screen.SwapBuffers();
        spin_ = spin_ + 1 == Steps ? 0 : spin_ + 1;
        Move();
    }

    static void Move()
    {
        centerX_ += velX_;
        centerY_ += velY_;
        if (centerX_ > MaxCenterX || centerX_ < MinCenterX)
            velX_ = -velX_;
        if (centerY_ > MaxCenterY || centerY_ < MinCenterY)
            velY_ = -velY_;
        olderLeft_ = oldLeft_;
        olderTop_ = oldTop_;
        oldLeft_ = left_;
        oldTop_ = top_;
        left_ = (uint)(centerX_ - Radius);
        top_ = (uint)(centerY_ - Radius);
    }

    static void DrawRings()
    {
        uint ringBase = 0;
        for (uint ring = 0; ring < Rings; ring++)
        {
            uint step = spin_;
            uint index = ringBase + step;
            for (uint j = 0; j < Points; j++)
            {
                step += Spacing;
                if (step >= Steps)
                    step -= Steps;
                uint next = ringBase + step;
                if ((Visible[index] & RingBit) != 0)
                    C64.Screen.DrawLine(left_ + PointX[index], top_ + PointY[index], left_ + PointX[next], top_ + PointY[next]);
                index = next;
            }
            ringBase += Steps;
        }
    }

    static void DrawMeridians()
    {
        uint step = spin_;
        for (uint m = 0; m < Meridians; m++)
        {
            uint index = step;
            uint flags = Visible[index];
            if ((flags & NorthBit) != 0)
                C64.Screen.DrawLine(left_ + northX_, top_ + northY_, left_ + PointX[index], top_ + PointY[index]);
            for (uint ring = 1; ring < Rings; ring++)
            {
                if ((flags & DownBit) != 0)
                    C64.Screen.DrawLine(left_ + PointX[index], top_ + PointY[index], left_ + PointX[index + Steps], top_ + PointY[index + Steps]);
                index += Steps;
                flags = Visible[index];
            }
            if ((flags & DownBit) != 0)
                C64.Screen.DrawLine(left_ + PointX[index], top_ + PointY[index], left_ + southX_, top_ + southY_);
            step += 2 * Spacing;
            if (step >= Steps)
                step -= Steps;
        }
    }
}
