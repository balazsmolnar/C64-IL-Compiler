using System;
using C64Lib;

namespace Demo;

// Continuously rotating solid cube: 8-vertex/6-face projection, in integer
// (fixed-point) arithmetic only -- a float multiply in the BASIC ROM costs
// about 2,000 cycles, a 16-bit integer one a tenth of that.
//
// Units: coordinates are in quarter pixels (Quarter); sines are tabled as
// 64 * sin (SinX) or Quarter * CubeSize * sin (SinY, the way BuildBasis
// uses them), over a whole turn, with MathF.Sin at start-up (BuildTables):
// floats only there, none in the rendering loop. The two rotation angles advance one table
// step every frame at different, unsynchronized rates (40 and 80 steps a
// turn, about 0.16 and 0.08 radians a frame), so the combined tumble doesn't
// repeat on a simple, visually-obvious cycle the way two equal rates would.
//
// long is 16-bit and signed here, and >> on it shifts logically, so a
// signed value is scaled down by adding a bias, shifting it as a ulong and
// taking the bias off again (Shift6/Shift8). Every product stays within
// +-32767.
//
// Initialised through Init(), not a constructor body: this compiler never
// runs a constructor body for an ordinary class (OpNewObj hardcodes no ctor
// call) and now rejects one at compile time -- see Compiler/Operands/
// OperandBase.cs.
//
// Without double buffering each frame erases the previous one and draws the
// new one face by face (UpdateFaces), not "erase all, then draw all": the
// latter makes the whole cube vanish for a moment every frame (blinking).
//
// The bounds below keep every projected coordinate inside 0-255 (the
// vertices are uint, 8 bits here) and the cube on the 200-line screen,
// including at its closest (zOffset_ == MinZOffset), where it looks
// largest.
class RotatingCube
{
    const long Quarter = 4;                         // units per pixel
    const long CubeSize = 16;                       // half-edge, pixels
    const long CubeQ = CubeSize * Quarter;
    const long CamDist = 150;                       // pixels
    // A face is visible when its normal's z is below -CubeSize/CamDist; az_,
    // bz_ and cz_ are those normals times CubeQ: 64 * 16/150 = 6.8.
    const long FaceTolerance = 7;
    const long MinZOffset = -25 * Quarter;
    const long MaxZOffset = 25 * Quarter;
    const long MinCenterX = 65;
    const long MaxCenterX = 185;
    const long MinCenterY = 65;
    const long MaxCenterY = 130;

    const uint StepsY = 40;
    const uint StepsX = 80;
    // CubeQ * sin(2 pi i / 40) and 64 * sin(2 pi i / 80), built in Init.
    static readonly int[] SinY = new int[StepsY];
    static readonly int[] SinX = new int[StepsX];
    // Perspective: 64 * CamDist / d for a distance d of 85 to 210 pixels
    // (the cube's centre is CamDist +- 25 away, a step more before it
    // bounces, and its corners up to 28 more), built in Init.
    const uint MinDistance = 85;
    const uint Distances = 126;
    static readonly uint[] Recip = new uint[Distances];

    uint angleY_, angleX_;
    // Rotated cube axes, see BuildBasis.
    long ax_, ay_, az_, cx_, cy_, cz_, by_, bz_;
    // Quarter * CamDist + zOffset_, for this frame's projections.
    long camZ_;
    uint lastVx_, lastVy_;

    uint pvx0_, pvy0_, pvx1_, pvy1_, pvx2_, pvy2_, pvx3_, pvy3_;
    uint pvx4_, pvy4_, pvx5_, pvy5_, pvx6_, pvy6_, pvx7_, pvy7_;
    // Whether each of the 6 faces was drawn last frame (see UpdateFaces).
    bool visXp_, visXn_, visYp_, visYn_, visZp_, visZn_;

    // Double-buffered mode (see Init): the hidden buffer still holds the
    // frame from two swaps ago, so that frame's vertices (ppv*) and face
    // visibility (pvis*) are kept as well.
    bool doubleBuffered_;
    uint ppvx0_, ppvy0_, ppvx1_, ppvy1_, ppvx2_, ppvy2_, ppvx3_, ppvy3_;
    uint ppvx4_, ppvy4_, ppvx5_, ppvy5_, ppvx6_, ppvy6_, ppvx7_, ppvy7_;
    bool pvisXp_, pvisXn_, pvisYp_, pvisYn_, pvisZp_, pvisZn_;

    // The cube's screen position (pixels) and its distance on top of
    // CamDist (quarter pixels; negative is closer) move every frame and
    // bounce off their bounds.
    long centerX_, centerY_, zOffset_;
    long velX_, velY_, velZ_;

    // One color per axis pair of faces -- Background is deliberately not
    // used here (see Program.cs): a face fill using the same color as the
    // screen's own background would be invisible.
    const BitmapColorSource ColorX = BitmapColorSource.MatrixHigh;
    const BitmapColorSource ColorY = BitmapColorSource.MatrixLow;
    const BitmapColorSource ColorZ = BitmapColorSource.ColorRam;

    // Once: the tables.
    public void Init()
    {
        BuildTables();
    }

    // Every time the cube comes on (right after SetScreenMode, which clears
    // both buffers and shows buffer 0): back to its starting position, no
    // frames to erase yet.
    public void Start()
    {
        angleY_ = 0;
        angleX_ = 5;    // an initial tilt of about 0.4 radians
        centerX_ = 128;
        centerY_ = 100;
        velX_ = 4;
        velY_ = 3;
        zOffset_ = 0;
        velZ_ = 6;      // 1.5 pixels
        visXp_ = visXn_ = visYp_ = visYn_ = visZp_ = visZn_ = false;
        pvisXp_ = pvisXn_ = pvisYp_ = pvisYn_ = pvisZp_ = pvisZn_ = false;

        // C64.Screen.DoubleBuffered lets one build be compared both ways
        // (patch its own backing byte to see the flicker the double
        // buffer removes -- see its own doc comment) without this demo
        // needing to know or declare any address itself.
        doubleBuffered_ = C64.Screen.DoubleBuffered();
        if (doubleBuffered_)
        {
            // Buffer 0 is being shown; draw into the hidden buffer 1. Both
            // buffers' color matrices already have the 3 face colors
            // (Program.cs's SetBitmapColors fills both whenever double
            // buffering is compiled in).
            C64.Screen.SetDrawBuffer(1);
        }
    }

    // The only float arithmetic left, once at start-up: MathF.Sin through the
    // BASIC ROM. (float -> int is 8 bits here, which every table value fits.)
    static void BuildTables()
    {
        BuildSines(SinY, StepsY, CubeQ);
        BuildSines(SinX, StepsX, 64f);
        for (uint i = 0; i < Distances; i++)
        {
            ulong d = i + MinDistance;
            Recip[i] = (uint)((64UL * CamDist + d / 2) / d);
        }
    }

    // scale * sin of a whole turn in `steps` steps (a multiple of 4). Only the
    // first quarter goes through the ROM (about 8,000 instructions a call);
    // the rest mirrors it: sin(pi - a) = sin(a), sin(pi + a) = -sin(a).
    static void BuildSines(int[] sines, uint steps, float scale)
    {
        uint half = steps / 2;
        for (uint i = 0; i <= steps / 4; i++)
        {
            int value = Round(scale * MathF.Sin(i * (2f * MathF.PI / steps)));
            sines[i] = value;
            sines[half - i] = value;
            sines[half + i] = -value;
            if (i > 0)
                sines[steps - i] = -value;
        }
    }

    // To the nearest whole number, for -127..127.
    static int Round(float value)
    {
        bool negative = value < 0f;
        return (int)(negative ? value - 0.5f : value + 0.5f);
    }

    // value / 64 and value / 256, rounded down, for -32768..32767.
    static long Shift6(long value) => (long)((ulong)(value + 32768) >> 6) - 512;
    static long Shift8(long value) => (long)((ulong)(value + 32768) >> 8) - 128;

    static uint Next(uint step, uint steps) => step + 1 == steps ? 0 : step + 1;
    static uint QuarterTurn(uint step, uint steps) => step + steps / 4 < steps ? step + steps / 4 : step + steps / 4 - steps;

    public void Step()
    {
        BuildBasis();
        camZ_ = Quarter * CamDist + zOffset_;

        // Every vertex is (+-1,+-1,+-1)*CubeSize, so its rotated position is
        // +-A +-B +-C (the rotated axis vectors, size folded in). Opposite
        // vertices are exact negatives, so 4 sums cover all 8 vertices and
        // the other 4 use ProjectNeg (which projects -p without negating).
        //   v6 = P6   v0 = -P6     v7 = P7   v1 = -P7
        //   v2 = P2   v4 = -P2     v3 = P3   v5 = -P3
        long bcx = cx_;
        long bcy = by_ + cy_;
        long bcz = bz_ + cz_;
        long bmcx = -cx_;
        long bmcy = by_ - cy_;
        long bmcz = bz_ - cz_;

        long p6x = ax_ + bcx; long p6y = ay_ + bcy; long p6z = az_ + bcz;
        long p7x = bcx - ax_; long p7y = bcy - ay_; long p7z = bcz - az_;
        long p2x = ax_ + bmcx; long p2y = ay_ + bmcy; long p2z = az_ + bmcz;
        long p3x = bmcx - ax_; long p3y = bmcy - ay_; long p3z = bmcz - az_;

        ProjectNeg(p6x, p6y, p6z); uint vx0 = lastVx_; uint vy0 = lastVy_;
        ProjectNeg(p7x, p7y, p7z); uint vx1 = lastVx_; uint vy1 = lastVy_;
        Project(p2x, p2y, p2z); uint vx2 = lastVx_; uint vy2 = lastVy_;
        Project(p3x, p3y, p3z); uint vx3 = lastVx_; uint vy3 = lastVy_;
        ProjectNeg(p2x, p2y, p2z); uint vx4 = lastVx_; uint vy4 = lastVy_;
        ProjectNeg(p3x, p3y, p3z); uint vx5 = lastVx_; uint vy5 = lastVy_;
        Project(p6x, p6y, p6z); uint vx6 = lastVx_; uint vy6 = lastVy_;
        Project(p7x, p7y, p7z); uint vx7 = lastVx_; uint vy7 = lastVy_;

        if (doubleBuffered_)
        {
            UpdateFacesBuffered(vx0, vy0, vx1, vy1, vx2, vy2, vx3, vy3,
                                vx4, vy4, vx5, vy5, vx6, vy6, vx7, vy7);
            C64.Screen.SwapBuffers();
        }
        else
        {
            UpdateFaces(vx0, vy0, vx1, vy1, vx2, vy2, vx3, vy3,
                        vx4, vy4, vx5, vy5, vx6, vy6, vx7, vy7);
        }

        pvx0_ = vx0; pvy0_ = vy0; pvx1_ = vx1; pvy1_ = vy1;
        pvx2_ = vx2; pvy2_ = vy2; pvx3_ = vx3; pvy3_ = vy3;
        pvx4_ = vx4; pvy4_ = vy4; pvx5_ = vx5; pvy5_ = vy5;
        pvx6_ = vx6; pvy6_ = vy6; pvx7_ = vx7; pvy7_ = vy7;

        angleY_ = Next(angleY_, StepsY);
        angleX_ = Next(angleX_, StepsX);

        centerX_ += velX_;
        centerY_ += velY_;
        zOffset_ += velZ_;
        if (centerX_ > MaxCenterX || centerX_ < MinCenterX)
            velX_ = -velX_;
        if (centerY_ > MaxCenterY || centerY_ < MinCenterY)
            velY_ = -velY_;
        if (zOffset_ > MaxZOffset || zOffset_ < MinZOffset)
            velZ_ = -velZ_;
    }

    // The rotated cube axes (X/Y/Z unit vectors after rotating about Y then
    // X, times CubeQ). B.x is 0.
    //   X axis -> (ax_, ay_, az_)   Y axis -> (0, by_, bz_)   Z axis -> (cx_, cy_, cz_)
    void BuildBasis()
    {
        long sc = SinY[QuarterTurn(angleY_, StepsY)];     // CubeQ * cos
        long ss = SinY[angleY_];
        long cosAx = SinX[QuarterTurn(angleX_, StepsX)];  // 64 * cos
        long sinAx = SinX[angleX_];
        by_ = Shift6(CubeQ * cosAx);
        bz_ = Shift6(CubeQ * sinAx);
        ax_ = sc;
        ay_ = Shift6(ss * sinAx);
        az_ = -Shift6(ss * cosAx);
        cx_ = ss;
        cy_ = -Shift6(sc * sinAx);
        cz_ = Shift6(sc * cosAx);
    }

    // Perspective-projects a rotated point (x, y, z), in quarter pixels,
    // into lastVx_/lastVy_; two output fields because this compiler
    // supports neither tuples nor out params. x * Recip is the screen offset
    // times 256 (Quarter * 64).
    void Project(long x, long y, long z)
    {
        uint scale = Recip[(uint)((ulong)(camZ_ + z) / (ulong)Quarter - MinDistance)];
        lastVx_ = (uint)(centerX_ + Shift8(x * scale));
        lastVy_ = (uint)(centerY_ - Shift8(y * scale));
    }

    // Same as Project(-x, -y, -z), without the negations.
    void ProjectNeg(long x, long y, long z)
    {
        uint scale = Recip[(uint)((ulong)(camZ_ - z) / (ulong)Quarter - MinDistance)];
        lastVx_ = (uint)(centerX_ - Shift8(x * scale));
        lastVy_ = (uint)(centerY_ + Shift8(y * scale));
    }

    // Hidden-surface removal by back-face culling: a cube is convex, so a
    // face is visible exactly when it faces the camera. With the camera at
    // z = -CamDist, the face whose outward normal is the rotated axis n
    // (unit length) is visible when n.z < -CubeSize/CamDist; az_/bz_/cz_
    // are those axes' z components times CubeQ, hence the FaceTolerance
    // threshold.
    //
    // Erases each previously visible old face and draws each now-visible
    // new one, one face at a time (see class comment -- same reasoning as
    // the old per-edge interleaving, just at face granularity now that
    // faces are filled solid instead of outlined). The old vertices are
    // read from the pv*_ fields (Step overwrites them after this returns)
    // and the old visibility from vis*_; on the first frame both are
    // empty, so nothing is erased.
    void UpdateFaces(uint nx0, uint ny0, uint nx1, uint ny1, uint nx2, uint ny2, uint nx3, uint ny3,
                     uint nx4, uint ny4, uint nx5, uint ny5, uint nx6, uint ny6, uint nx7, uint ny7)
    {
        bool xp = az_ < -FaceTolerance;   // +X face (v1,v2,v6,v5)
        bool xn = az_ > FaceTolerance;    // -X face (v3,v0,v4,v7)
        bool yp = bz_ < -FaceTolerance;   // +Y face (v2,v3,v7,v6)
        bool yn = bz_ > FaceTolerance;    // -Y face (v0,v1,v5,v4)
        bool zp = cz_ < -FaceTolerance;   // +Z face (v4,v5,v6,v7)
        bool zn = cz_ > FaceTolerance;    // -Z face (v0,v1,v2,v3)

        if (visZn_) C64.Screen.FillQuad(pvx0_, pvy0_, pvx1_, pvy1_, pvx2_, pvy2_, pvx3_, pvy3_, false, ColorZ);
        if (zn) C64.Screen.FillQuad(nx0, ny0, nx1, ny1, nx2, ny2, nx3, ny3, true, ColorZ);
        visZn_ = zn;
        if (visZp_) C64.Screen.FillQuad(pvx4_, pvy4_, pvx5_, pvy5_, pvx6_, pvy6_, pvx7_, pvy7_, false, ColorZ);
        if (zp) C64.Screen.FillQuad(nx4, ny4, nx5, ny5, nx6, ny6, nx7, ny7, true, ColorZ);
        visZp_ = zp;
        if (visYn_) C64.Screen.FillQuad(pvx0_, pvy0_, pvx1_, pvy1_, pvx5_, pvy5_, pvx4_, pvy4_, false, ColorY);
        if (yn) C64.Screen.FillQuad(nx0, ny0, nx1, ny1, nx5, ny5, nx4, ny4, true, ColorY);
        visYn_ = yn;
        if (visYp_) C64.Screen.FillQuad(pvx2_, pvy2_, pvx3_, pvy3_, pvx7_, pvy7_, pvx6_, pvy6_, false, ColorY);
        if (yp) C64.Screen.FillQuad(nx2, ny2, nx3, ny3, nx7, ny7, nx6, ny6, true, ColorY);
        visYp_ = yp;
        if (visXp_) C64.Screen.FillQuad(pvx1_, pvy1_, pvx2_, pvy2_, pvx6_, pvy6_, pvx5_, pvy5_, false, ColorX);
        if (xp) C64.Screen.FillQuad(nx1, ny1, nx2, ny2, nx6, ny6, nx5, ny5, true, ColorX);
        visXp_ = xp;
        if (visXn_) C64.Screen.FillQuad(pvx3_, pvy3_, pvx0_, pvy0_, pvx4_, pvy4_, pvx7_, pvy7_, false, ColorX);
        if (xn) C64.Screen.FillQuad(nx3, ny3, nx0, ny0, nx4, ny4, nx7, ny7, true, ColorX);
        visXn_ = xn;
    }

    // Double-buffered version of UpdateFaces: everything is drawn into the
    // hidden buffer, which still holds the frame from two swaps ago, so
    // that frame's faces are erased (all of them first -- nothing new to
    // clip yet), the new frame's visible faces are drawn, and Step then
    // swaps. Nothing is ever shown half-updated, so there is no blinking.
    // The vertex history shifts in Step; only face visibility shifts here.
    void UpdateFacesBuffered(uint nx0, uint ny0, uint nx1, uint ny1, uint nx2, uint ny2, uint nx3, uint ny3,
                             uint nx4, uint ny4, uint nx5, uint ny5, uint nx6, uint ny6, uint nx7, uint ny7)
    {
        bool xp = az_ < -FaceTolerance;
        bool xn = az_ > FaceTolerance;
        bool yp = bz_ < -FaceTolerance;
        bool yn = bz_ > FaceTolerance;
        bool zp = cz_ < -FaceTolerance;
        bool zn = cz_ > FaceTolerance;

        // Erase the frame this buffer still holds: one filled rectangle over
        // its 8 vertices' bounding box is cheaper than refilling its faces
        // (no trapezoid setup), even though it covers more pixels. Nothing
        // was drawn there yet in the first two frames.
        if (pvisZn_ || pvisZp_ || pvisYn_ || pvisYp_ || pvisXp_ || pvisXn_)
            EraseOldFrame();

        // Draw the new frame.
        if (zn) C64.Screen.FillQuad(nx0, ny0, nx1, ny1, nx2, ny2, nx3, ny3, true, ColorZ);
        if (zp) C64.Screen.FillQuad(nx4, ny4, nx5, ny5, nx6, ny6, nx7, ny7, true, ColorZ);
        if (yn) C64.Screen.FillQuad(nx0, ny0, nx1, ny1, nx5, ny5, nx4, ny4, true, ColorY);
        if (yp) C64.Screen.FillQuad(nx2, ny2, nx3, ny3, nx7, ny7, nx6, ny6, true, ColorY);
        if (xp) C64.Screen.FillQuad(nx1, ny1, nx2, ny2, nx6, ny6, nx5, ny5, true, ColorX);
        if (xn) C64.Screen.FillQuad(nx3, ny3, nx0, ny0, nx4, ny4, nx7, ny7, true, ColorX);

        // History: what was one frame back is now two back.
        ppvx0_ = pvx0_; ppvy0_ = pvy0_;
        ppvx1_ = pvx1_; ppvy1_ = pvy1_;
        ppvx2_ = pvx2_; ppvy2_ = pvy2_;
        ppvx3_ = pvx3_; ppvy3_ = pvy3_;
        ppvx4_ = pvx4_; ppvy4_ = pvy4_;
        ppvx5_ = pvx5_; ppvy5_ = pvy5_;
        ppvx6_ = pvx6_; ppvy6_ = pvy6_;
        ppvx7_ = pvx7_; ppvy7_ = pvy7_;
        pvisZn_ = visZn_; visZn_ = zn;
        pvisZp_ = visZp_; visZp_ = zp;
        pvisYn_ = visYn_; visYn_ = yn;
        pvisYp_ = visYp_; visYp_ = yp;
        pvisXp_ = visXp_; visXp_ = xp;
        pvisXn_ = visXn_; visXn_ = xn;
    }

    // Clears the bounding box of the frame two swaps ago (ppv*_).
    void EraseOldFrame()
    {
        uint minX = Min4(Min4(ppvx0_, ppvx1_, ppvx2_, ppvx3_), ppvx4_, ppvx5_, Min(ppvx6_, ppvx7_));
        uint maxX = Max4(Max4(ppvx0_, ppvx1_, ppvx2_, ppvx3_), ppvx4_, ppvx5_, Max(ppvx6_, ppvx7_));
        uint minY = Min4(Min4(ppvy0_, ppvy1_, ppvy2_, ppvy3_), ppvy4_, ppvy5_, Min(ppvy6_, ppvy7_));
        uint maxY = Max4(Max4(ppvy0_, ppvy1_, ppvy2_, ppvy3_), ppvy4_, ppvy5_, Max(ppvy6_, ppvy7_));
        C64.Screen.DrawRectangle(minX, minY, maxX, maxY, filled: true, on: false);
    }

    static uint Min(uint a, uint b) => a < b ? a : b;
    static uint Max(uint a, uint b) => a > b ? a : b;
    static uint Min4(uint a, uint b, uint c, uint d) => Min(Min(a, b), Min(c, d));
    static uint Max4(uint a, uint b, uint c, uint d) => Max(Max(a, b), Max(c, d));
}
