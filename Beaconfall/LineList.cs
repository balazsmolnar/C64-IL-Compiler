using C64Lib;

namespace Beaconfall;

// Double buffered, mostly without clearing the screen: every line drawn
// into a buffer is recorded, and the next time that buffer is drawn into
// (two frames later) the lines are drawn again with on: false first.
// Erasing a frame costs about what drawing it did; past ClearAbove lines
// clearing the whole bitmap (about 45,000 cycles) is cheaper, and done.
static class LineList
{
    const uint Max = 120;           // lines a frame (an array holds 255 bytes)
    // Each buffer's lines.
    static ulong[] x0a_, x1a_, x0b_, x1b_;
    static uint[] y0a_, y1a_, y0b_, y1b_;
    static uint countA_, countB_;
    // The buffer being drawn into, and its lines.
    public static uint Buffer;
    static ulong[] x0_, x1_;
    static uint[] y0_, y1_;
    static uint count_;
    // Whether Begin erased anything but ground markers (two pixels side by
    // side), which might have crossed the horizon.
    public static bool Touched;
    // Whether Begin cleared the whole bitmap.
    public static bool Cleared;
    const uint ClearAbove = 30;

    // Right after SetScreenMode (both buffers clear, buffer 0 shown).
    public static void Init()
    {
        x0a_ = new ulong[Max];
        x1a_ = new ulong[Max];
        x0b_ = new ulong[Max];
        x1b_ = new ulong[Max];
        y0a_ = new uint[Max];
        y1a_ = new uint[Max];
        y0b_ = new uint[Max];
        y1b_ = new uint[Max];
        countA_ = 0;
        countB_ = 0;
        Buffer = 1;
        C64.Screen.SetDrawBuffer(1);
    }

    // Erases what this buffer showed two frames ago; drawing starts over.
    public static void Begin()
    {
        uint old;
        if (Buffer == 0)
        {
            x0_ = x0a_; x1_ = x1a_; y0_ = y0a_; y1_ = y1a_;
            old = countA_;
        }
        else
        {
            x0_ = x0b_; x1_ = x1b_; y0_ = y0b_; y1_ = y1b_;
            old = countB_;
        }
        Touched = false;
        Cleared = old > ClearAbove;
        if (Cleared)
        {
            C64.Screen.ClearBitmap();
            old = 0;
        }
        for (uint i = 0; i < old; i++)
        {
            ulong x0 = x0_[i], x1 = x1_[i];
            uint y0 = y0_[i], y1 = y1_[i];
            C64.Screen.DrawLine(x0, y0, x1, y1, on: false);
            if (y0 != y1 || x1 != x0 + 1)
                Touched = true;
        }
        count_ = 0;
    }

    // Draws a line (inside the screen) and records it; past Max it is not drawn.
    public static void Add(ulong x0, uint y0, ulong x1, uint y1)
    {
        if (count_ >= Max)
            return;
        uint i = count_;
        x0_[i] = x0; y0_[i] = y0; x1_[i] = x1; y1_[i] = y1;
        count_++;
        C64.Screen.DrawLine(x0, y0, x1, y1);
    }

    // Shows this frame and moves on to the other buffer.
    public static void End()
    {
        if (Buffer == 0)
            countA_ = count_;
        else
            countB_ = count_;
        C64.Screen.SwapBuffers();
        Buffer ^= 1;
    }
}
