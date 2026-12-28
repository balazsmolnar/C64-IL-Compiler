using C64Lib;

namespace Beaconfall;

// Double buffered without clearing the screen: the cells drawn on in a
// buffer are recorded as rectangles, and cleared the next time that buffer
// is drawn into (two frames later). A clear may take a bit of something else
// with it, which does not matter: everything is drawn again every frame.
static class EraseList
{
    const uint Max = 40;            // rectangles a buffer
    // Buffer 0's rectangles, then buffer 1's.
    static uint[] column_ = new uint[2 * Max];
    static uint[] row_ = new uint[2 * Max];
    static uint[] width_ = new uint[2 * Max];
    static uint[] height_ = new uint[2 * Max];
    static uint[] end_ = new uint[2];
    // The buffer being drawn into, and where its next rectangle goes.
    public static uint Buffer;
    static uint next_;

    // Right after SetScreenMode (both buffers clear, buffer 0 shown).
    public static void Init()
    {
        end_[0] = 0;
        end_[1] = Max;
        Buffer = 1;
        C64.Screen.SetDrawBuffer(1);
    }

    // Erases what this buffer showed two frames ago; drawing starts over.
    public static void Begin()
    {
        uint first = Buffer == 0 ? 0 : Max;
        uint end = end_[Buffer];
        for (uint i = first; i < end; i++)
            C64.Screen.ClearCells(column_[i], row_[i], width_[i], height_[i]);
        next_ = first;
    }

    // Records a rectangle of cells. False past Max: then it must not be
    // drawn on, as nothing would erase it.
    public static bool Add(uint column, uint row, uint width, uint height)
    {
        uint i = next_;
        if (i == (Buffer == 0 ? Max : 2 * Max))
            return false;
        column_[i] = column;
        row_[i] = row;
        width_[i] = width;
        height_[i] = height;
        next_ = i + 1;
        return true;
    }

    // Draws a ground marker: two pixels side by side, in one cell.
    public static void AddMarker(ulong x, uint y)
    {
        if (x > (ulong)Clip.MaxX || !Add((uint)(x >> 3), y >> 3, 1, 1))
            return;
        x &= 0xFFFE;
        C64.Screen.DrawLine(x, y, x + 1, y);
    }

    // Shows this frame and moves on to the other buffer.
    public static void End()
    {
        end_[Buffer] = next_;
        C64.Screen.SwapBuffers();
        Buffer ^= 1;
    }
}
