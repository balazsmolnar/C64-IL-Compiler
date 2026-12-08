using C64Lib;

namespace Demo;

// Warp speed: stars fly at the viewer in perspective, each drawn as a streak
// from where it was a frame ago to where it is now, so the near ones stretch
// into long lines toward the edges. A star that leaves the screen or
// reaches the viewer starts again far away at a random position.
//
// Double buffered without clearing the screen: the hidden buffer still
// holds the streaks drawn two frames ago, so each star keeps its last two
// streaks, one per buffer (star i's streak for buffer p at index
// p * Stars + i), and erases that buffer's before drawing the new one there.
// A streak with Y0 == None is not on the screen.
//
// x and y are -128..127 (int is 8 bits here), z the distance, 17..240;
// on screen x is 160 + x * 64 / z through a reciprocal table (Recip[z] =
// 4096 / z, so the offset is (x * Recip[z]) >> 6), 0..319.
static class Starfield
{
    const uint Stars = 32;
    const uint MinZ = 17;
    const uint MaxZ = 240;
    const uint Speed = 8;
    const long CenterX = 160;
    const long CenterY = 100;
    const uint None = 255;

    static uint[] Recip;
    static int[] StarX;
    static int[] StarY;
    static uint[] StarZ;
    // The streaks, from (x0, y0) to (x1, y1), both buffers'.
    static ulong[] X0;
    static ulong[] X1;
    static uint[] Y0;
    static uint[] Y1;
    // Stars when the hidden buffer is buffer 1, else 0; the other buffer's.
    static uint this_, other_;

    static ulong random_ = 0xACE1;
    static ulong screenX_;
    static uint screenY_;

    // Every time it comes on (right after SetScreenMode, which clears both
    // buffers and shows buffer 0): its tables (which exist only during its
    // turn), stars spread out over every distance, nothing on the screen.
    public static void Start()
    {
        Recip = new uint[MaxZ + 1];
        StarX = new int[Stars];
        StarY = new int[Stars];
        StarZ = new uint[Stars];
        X0 = new ulong[2 * Stars];
        X1 = new ulong[2 * Stars];
        Y0 = new uint[2 * Stars];
        Y1 = new uint[2 * Stars];
        this_ = Stars;          // drawing into buffer 1 first
        other_ = 0;
        for (uint z = MinZ; z <= MaxZ; z++)
            Recip[z] = (uint)((4096UL + z / 2) / z);
        for (uint i = 0; i < Stars; i++)
        {
            NewStar(i);
            StarZ[i] = MinZ + Speed + (uint)(Random() % (MaxZ - MinZ - Speed));
            Y0[i] = None;
            Y0[Stars + i] = None;
        }
        C64.Screen.SetDrawBuffer(1);
    }

    // When its turn ends.
    public static void End()
    {
        Recip = null;
        StarX = null;
        StarY = null;
        StarZ = null;
        X0 = null;
        X1 = null;
        Y0 = null;
        Y1 = null;
    }

    // 16-bit xorshift (7, 9, 8), its shifts as multiplications and
    // divisions by powers of two (which the compiler turns into shifts).
    static ulong Random()
    {
        random_ ^= random_ * 128;
        random_ ^= random_ / 512;
        random_ ^= random_ * 256;
        return random_;
    }

    // A new star far away, not too near the middle (it would hardly move).
    static void NewStar(uint i)
    {
        int x, y;
        do
        {
            x = (int)((long)(Random() & 0xFF) - 128);
            y = (int)((long)(Random() & 0xFF) - 128);
        } while (x > -16 && x < 16 && y > -16 && y < 16);
        StarX[i] = x;
        StarY[i] = y;
        StarZ[i] = MaxZ;
    }

    static long Shift6(long value) => (long)((ulong)(value + 32768) >> 6) - 512;

    // Star i on the screen into screenX_/screenY_; false when it is off it.
    static bool Project(uint i)
    {
        uint scale = Recip[StarZ[i]];
        long x = CenterX + Shift6((long)StarX[i] * scale);
        long y = CenterY + Shift6((long)StarY[i] * scale);
        if (x < 0 || x > 319 || y < 0 || y > 199)
            return false;
        screenX_ = (ulong)x;
        screenY_ = (uint)y;
        return true;
    }

    public static void Step()
    {
        uint mine = this_, last = other_;
        for (uint i = 0; i < Stars; i++)
        {
            if (Y0[mine] != None)
                C64.Screen.DrawLine(X0[mine], Y0[mine], X1[mine], Y1[mine], on: false);

            // From where it was last frame (if it was on the screen) to
            // where it is now; a new star is a dot.
            bool fresh = Y0[last] == None;
            uint z = StarZ[i] - Speed;
            StarZ[i] = z;
            if (z < MinZ || !Project(i))
            {
                NewStar(i);
                Project(i);
                fresh = true;
            }
            ulong x0 = fresh ? screenX_ : X1[last];
            uint y0 = fresh ? screenY_ : Y1[last];
            C64.Screen.DrawLine(x0, y0, screenX_, screenY_);
            X0[mine] = x0; Y0[mine] = y0; X1[mine] = screenX_; Y1[mine] = screenY_;
            mine++;
            last++;
        }
        C64.Screen.SwapBuffers();
        this_ = other_;
        other_ = mine - Stars;
    }
}
