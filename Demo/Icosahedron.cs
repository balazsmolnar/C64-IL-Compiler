using System;
using C64Lib;

namespace Demo;

// A flat-shaded icosahedron (20 triangles, 12 vertices) tumbling and
// bouncing in perspective, lit from the upper left front: each face takes
// one of nine shades of gold from the angle between it and the light: the
// three multicolor sources (MatrixHigh yellow, MatrixLow orange, ColorRam
// brown) and, between each two, a quarter, a half and three quarters of
// the darker one mixed in (FillQuadMixed).
//
// The vertices are (0, +-1, +-phi) and its two rotations through the axes,
// so after rotating the three axes (the cube's BuildBasis, plus each axis
// times phi) every vertex is a sum of two rotated axes, and opposite
// vertices are each other's negatives: 6 sums give all 12. Every face's
// centroid g is its normal times the same length, so it does for both
// tests: a face faces the camera (at distance D in front) exactly when
// (-D z - g) . g > 0, that is g.z < -|g|^2 / D, and its brightness is the
// dot product of the light with g. Both use the sum of its corners (3 g).
//
// Units as in RotatingCube: quarter pixels, sines 64 * sin, perspective
// through a reciprocal table. Double buffered: each frame clears the box
// the solid had two frames ago.
static class Icosahedron
{
    const long Quarter = 4;
    const long Unit = 16 * Quarter;         // the (1, 0, 0) vertex offset: 30-pixel corners
    const long PhiUnit = 104;               // Unit * phi
    const long CamDist = 150;               // pixels
    const long CamZ = CamDist * Quarter;

    // Perspective: 64 * CamDist / d for a corner distance d of 110 to 190
    // pixels (CamDist +- the 30-pixel corners, and some to spare).
    const uint MinDistance = 110;
    const uint Distances = 81;
    static uint[] Recip;

    const uint Steps = 64;
    static int[] Sin;               // 64 * sin(2 pi i / 64)

    // Faces (wound clockwise on screen, y down, when seen from outside).
    static readonly uint[] FaceA = { 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 5, 6, 7 };
    static readonly uint[] FaceB = { 2, 10, 4, 8, 6, 9, 3, 6, 4, 11, 7, 5, 10, 5, 9, 7, 8, 9, 11, 10 };
    static readonly uint[] FaceC = { 8, 2, 6, 4, 10, 3, 11, 4, 9, 6, 5, 8, 7, 7, 5, 11, 9, 8, 10, 11 };
    const uint Faces = 20;
    const uint Vertices = 12;

    // This frame's vertices: rotated (quarter pixels) and on screen. These
    // and the two tables above exist only during its turn (Start/End).
    static long[] PX;
    static long[] PY;
    static long[] PZ;
    static uint[] SX;
    static uint[] SY;

    // A face's corners add up to 3 g, 290 quarter pixels long: it faces the
    // camera when their z adds up to less than -3 |g|^2 / (CamDist *
    // Quarter) = -47.
    const long FacingZ = -47;
    // Light: toward the upper left and the viewer (-1, 1, -1); the dot
    // product with 3 g is 503 * cos(angle). Yellow above Brightest (cos
    // 0.87), then a shade darker every LevelStep (cos 0.12) down to brown.
    const long Brightest = 440;
    const long LevelStep = 60;
    const uint Darkest = 8;

    static uint angleY_, angleX_, half_;
    // The rotated axes, and the same times phi (see Build in Step).
    static long ux_, uy_, uz_, vy_, vz_, wx_, wy_, wz_;
    static long pux_, puy_, puz_, pvy_, pvz_, pwx_, pwy_, pwz_;

    static long centerX_, centerY_, velX_, velY_;
    // A corner is at most 39 pixels out (at its nearest).
    const long MinCenterX = 42;
    const long MaxCenterX = 212;
    const long MinCenterY = 42;
    const long MaxCenterY = 157;
    // This frame's box, and the two before it.
    static uint minX_, minY_, maxX_, maxY_;
    static uint oldMinX_, oldMinY_, oldMaxX_, oldMaxY_;
    static uint olderMinX_, olderMinY_, olderMaxX_, olderMaxY_;
    static uint lastX_, lastY_;

    // Every time it comes on (right after SetScreenMode, which clears both
    // buffers and shows buffer 0): its tables, nothing to erase yet.
    public static void Start()
    {
        Sin = new int[Steps];
        Recip = new uint[Distances];
        PX = new long[Vertices];
        PY = new long[Vertices];
        PZ = new long[Vertices];
        SX = new uint[Vertices];
        SY = new uint[Vertices];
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
            ulong d = i + MinDistance;
            Recip[i] = (uint)((64UL * CamDist + d / 2) / d);
        }
        angleY_ = 0;
        angleX_ = 6;
        centerX_ = 128;
        centerY_ = 100;
        velX_ = 3;
        velY_ = 2;
        minX_ = oldMinX_ = olderMinX_ = 128;
        maxX_ = oldMaxX_ = olderMaxX_ = 128;
        minY_ = oldMinY_ = olderMinY_ = 100;
        maxY_ = oldMaxY_ = olderMaxY_ = 100;
        C64.Screen.SetDrawBuffer(1);
    }

    // When its turn ends.
    public static void End()
    {
        Sin = null;
        Recip = null;
        PX = null;
        PY = null;
        PZ = null;
        SX = null;
        SY = null;
    }

    static long Shift6(long value) => value >> 6;
    static long Shift8(long value) => value >> 8;
    static uint QuarterTurn(uint step) => (step + Steps / 4) & (Steps - 1);

    public static void Step()
    {
        BuildBasis();
        Vertex(0, vy_ + pwy_, vz_ + pwz_, pwx_, 3);          // V + phi W
        Vertex(1, vy_ - pwy_, vz_ - pwz_, -pwx_, 2);         // V - phi W
        Vertex(4, uy_ + pvy_, uz_ + pvz_, ux_, 7);           // U + phi V
        Vertex(5, uy_ - pvy_, uz_ - pvz_, ux_, 6);           // U - phi V
        Vertex(8, puy_ + wy_, puz_ + wz_, pux_ + wx_, 11);   // phi U + W
        Vertex(9, puy_ - wy_, puz_ - wz_, pux_ - wx_, 10);   // phi U - W

        // The hidden buffer still holds the frame from two swaps ago.
        C64.Screen.DrawRectangle(olderMinX_, olderMinY_, olderMaxX_, olderMaxY_, filled: true, on: false);
        DrawFaces();
        C64.Screen.SwapBuffers();

        olderMinX_ = oldMinX_; olderMinY_ = oldMinY_; olderMaxX_ = oldMaxX_; olderMaxY_ = oldMaxY_;
        oldMinX_ = minX_; oldMinY_ = minY_; oldMaxX_ = maxX_; oldMaxY_ = maxY_;

        angleY_ = (angleY_ + 1) & (Steps - 1);
        half_ ^= 1;
        if (half_ == 0)
            angleX_ = (angleX_ + 1) & (Steps - 1);
        centerX_ += velX_;
        centerY_ += velY_;
        if (centerX_ > MaxCenterX || centerX_ < MinCenterX)
            velX_ = -velX_;
        if (centerY_ > MaxCenterY || centerY_ < MinCenterY)
            velY_ = -velY_;
    }

    // The rotated axes U, V, W (V's x is 0), each Unit long, and the same
    // times phi: rotation about y, then about x (as RotatingCube).
    static void BuildBasis()
    {
        long sinY = Sin[angleY_], cosY = Sin[QuarterTurn(angleY_)];
        long sinX = Sin[angleX_], cosX = Sin[QuarterTurn(angleX_)];

        long s = Shift6(Unit * sinY), c = Shift6(Unit * cosY);
        ux_ = c; uy_ = Shift6(s * sinX); uz_ = -Shift6(s * cosX);
        vy_ = Shift6(Unit * cosX); vz_ = Shift6(Unit * sinX);
        wx_ = s; wy_ = -Shift6(c * sinX); wz_ = Shift6(c * cosX);

        s = Shift6(PhiUnit * sinY); c = Shift6(PhiUnit * cosY);
        pux_ = c; puy_ = Shift6(s * sinX); puz_ = -Shift6(s * cosX);
        pvy_ = Shift6(PhiUnit * cosX); pvz_ = Shift6(PhiUnit * sinX);
        pwx_ = s; pwy_ = -Shift6(c * sinX); pwz_ = Shift6(c * cosX);
    }

    // Vertex i at (x, y, z) and its opposite (vertex opposite) at the
    // negative: rotated positions and their projections. Arguments in the
    // order y, z, x: every call's x sum is the simplest.
    static void Vertex(uint i, long y, long z, long x, uint opposite)
    {
        PX[i] = x; PY[i] = y; PZ[i] = z;
        PX[opposite] = -x; PY[opposite] = -y; PZ[opposite] = -z;
        Project(x, y, z);
        SX[i] = lastX_; SY[i] = lastY_;
        Project(-x, -y, -z);
        SX[opposite] = lastX_; SY[opposite] = lastY_;
    }

    static void Project(long x, long y, long z)
    {
        uint scale = Recip[(uint)((ulong)(CamZ + z) / (ulong)Quarter - MinDistance)];
        lastX_ = (uint)(centerX_ + Shift8(x * scale));
        lastY_ = (uint)(centerY_ - Shift8(y * scale));
    }

    static void DrawFaces()
    {
        minX_ = 255; minY_ = 255; maxX_ = 0; maxY_ = 0;
        for (uint i = 0; i < Vertices; i++)
        {
            uint x = SX[i], y = SY[i];
            if (x < minX_) minX_ = x;
            if (x > maxX_) maxX_ = x;
            if (y < minY_) minY_ = y;
            if (y > maxY_) maxY_ = y;
        }

        for (uint f = 0; f < Faces; f++)
        {
            uint a = FaceA[f], b = FaceB[f], c = FaceC[f];
            long z = PZ[a] + PZ[b] + PZ[c];
            if (z >= FacingZ)
                continue;
            long light = PY[a] + PY[b] + PY[c] - PX[a] - PX[b] - PX[c] - z;
            // 0 yellow .. 4 orange .. 8 brown: quarters of the next color down.
            uint level = 0;
            if (light <= Brightest)
            {
                level = 1 + (uint)((ulong)(Brightest - light) / (ulong)LevelStep);
                if (level > Darkest)
                    level = Darkest;
            }
            BitmapColorSource color = level < 4 ? BitmapColorSource.MatrixHigh
                                    : level < 8 ? BitmapColorSource.MatrixLow
                                    : BitmapColorSource.ColorRam;
            BitmapColorSource darker = level < 4 ? BitmapColorSource.MatrixLow : BitmapColorSource.ColorRam;
            uint cx = SX[c], cy = SY[c];
            C64.Screen.FillQuadMixed(SX[a], SY[a], SX[b], SY[b], cx, cy, cx, cy, color, darker, level & 3);
        }
    }
}
