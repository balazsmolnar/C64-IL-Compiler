using C64Lib;

namespace Beaconfall;

// The two buffers the view (rows 0-20) is drawn into in turn, without
// clearing them: the cells drawn on are recorded as rectangles, and cleared
// the next time that buffer is drawn into (two frames later). A clear may
// take a bit of something else with it, which does not matter: everything is
// drawn again every frame.
//
// Colours: a cell has two, the lines' and the background's. The cells above
// the horizon are black, for the sky to shine through (Sky), those below it
// dark grey. A rectangle can have a line colour of its own.
static class Canvas
{
    public const uint Rows = 21;
    const uint SkyColors = 0xF0;        // light grey on black
    const uint GroundColors = 0x3B;     // cyan on dark grey

    const uint Max = 40;                // rectangles a buffer
    // Buffer 0's rectangles, then buffer 1's.
    static uint[] column_ = new uint[2 * Max];
    static uint[] row_ = new uint[2 * Max];
    static uint[] width_ = new uint[2 * Max];
    static uint[] height_ = new uint[2 * Max];
    static bool[] painted_ = new bool[2 * Max];
    static uint[] end_ = new uint[2];
    // The ground's dots, the same way.
    const uint MaxDots = 25;
    static uint[] dotColumn_ = new uint[2 * MaxDots];
    static uint[] dotY_ = new uint[2 * MaxDots];
    static uint[] endDot_ = new uint[2];
    static uint nextDot_;
    // The row of cells the horizon is in, by buffer: the last with the sky's
    // colours.
    static uint[] skyRow_ = new uint[2];

    // The buffer being drawn into, and where its next rectangle goes.
    public static uint Buffer;
    static uint next_;

    // Both buffers empty, buffer 0 shown.
    public static void Init()
    {
        for (uint b = 0; b < 2; b++)
        {
            C64.Screen.SetDrawBuffer(b);
            C64.Screen.ClearCells(0, 0, 40, Rows);
            C64.Screen.PaintCells(0, 0, 40, Rows, SkyColors);
            skyRow_[b] = Rows - 1;
        }
        end_[0] = 0;
        end_[1] = Max;
        endDot_[0] = 0;
        endDot_[1] = MaxDots;
        Buffer = 1;
        Sky.Picture = 0;
        Sky.Swapped = true;
    }

    // Waits until the last frame is on the screen: the buffer it takes over
    // from is the one to draw into.
    public static void Ready()
    {
        while (!Sky.Swapped)
        {
        }
    }

    // A still picture: buffer 0 empty and shown, with the horizon on a row.
    public static void Still(uint horizonRow)
    {
        Init();
        C64.Screen.SetDrawBuffer(0);
        Buffer = 0;
        Begin(horizonRow);
        Buffer = 1;
        C64.Screen.SetDrawBuffer(1);
        Sky.HorizonRow = horizonRow;
        Sky.Column = 8;                 // away from the planet: there is text
        Sky.Offset = 0;
        Sky.Moved = true;
    }

    // Erases what this buffer showed two frames ago; drawing starts over.
    public static void Begin(uint horizonRow)
    {
        uint first = Buffer == 0 ? 0 : Max;
        uint end = end_[Buffer];
        for (uint i = first; i < end; i++)
        {
            C64.Screen.ClearCells(column_[i], row_[i], width_[i], height_[i]);
            if (painted_[i])
                Paint(column_[i], row_[i], width_[i], height_[i], SkyColors, GroundColors);
        }
        next_ = first;
        first = Buffer == 0 ? 0 : MaxDots;
        end = endDot_[Buffer];
        for (uint i = first; i < end; i++)
            C64.Screen.SetPixelByte(dotColumn_[i], dotY_[i], 0);
        nextDot_ = first;

        uint sky = horizonRow >> 3, was = skyRow_[Buffer];
        if (sky > was)
            C64.Screen.PaintCells(0, was + 1, 40, sky - was, SkyColors);
        else if (sky < was)
            C64.Screen.PaintCells(0, sky + 1, 40, was - sky, GroundColors);
        skyRow_[Buffer] = sky;
    }

    static void Paint(uint column, uint row, uint width, uint height, uint skyColors, uint groundColors)
    {
        uint above = skyRow_[Buffer] + 1;
        if (row >= above)
        {
            C64.Screen.PaintCells(column, row, width, height, groundColors);
            return;
        }
        above -= row;
        if (above >= height)
        {
            C64.Screen.PaintCells(column, row, width, height, skyColors);
            return;
        }
        C64.Screen.PaintCells(column, row, width, above, skyColors);
        C64.Screen.PaintCells(column, row + above, width, height - above, groundColors);
    }

    // Records a rectangle of cells to draw on. False past Max: then it must
    // not be drawn on, as nothing would erase it.
    public static bool Add(uint column, uint row, uint width, uint height)
    {
        uint i = next_;
        if (i == (Buffer == 0 ? Max : 2 * Max))
            return false;
        column_[i] = column;
        row_[i] = row;
        width_[i] = width;
        height_[i] = height;
        painted_[i] = false;
        next_ = i + 1;
        return true;
    }

    // The same, with a colour for the lines.
    public static bool Add(uint column, uint row, uint width, uint height, Colors color)
    {
        if (!Add(column, row, width, height))
            return false;
        painted_[next_ - 1] = true;
        uint line = (uint)color;
        line <<= 4;
        Paint(column, row, width, height, line, line | 11);
        return true;
    }

    // The cells of the box from (x0, y0) to (x1, y1), which may reach beyond
    // the view. False if none of it is in view.
    public static bool AddBox(long x0, long y0, long x1, long y1, Colors color)
    {
        if (x1 < 0 || y1 < 0 || x0 > Clip.MaxX || y0 > Clip.MaxY)
            return false;
        if (x0 < 0) x0 = 0;
        if (y0 < 0) y0 = 0;
        if (x1 > Clip.MaxX) x1 = Clip.MaxX;
        if (y1 > Clip.MaxY) y1 = Clip.MaxY;
        uint left = (uint)(x0 >> 3), top = (uint)y0 >> 3;
        return Add(left, top, (uint)(x1 >> 3) + 1 - left, ((uint)y1 >> 3) + 1 - top, color);
    }

    // A ground marker: two pixels side by side. Drawn first, before anything
    // that could share its byte, and erased by itself.
    public static void Dot(ulong x, uint y)
    {
        if (x > (ulong)Clip.MaxX || nextDot_ == (Buffer == 0 ? MaxDots : 2 * MaxDots))
            return;
        uint column = (uint)(x >> 3);
        dotColumn_[nextDot_] = column;
        dotY_[nextDot_] = y;
        nextDot_++;
        C64.Screen.SetPixelByte(column, y, DotPixels[(uint)x & 7]);
    }

    static readonly uint[] DotPixels = { 0xC0, 0xC0, 0x30, 0x30, 0x0C, 0x0C, 0x03, 0x03 };

    // A line from anywhere to anywhere, what is in view of it. (Its cells have
    // been recorded.)
    public static void Line(long x0, long y0, long x1, long y1)
    {
        uint a = Clip.Code(x0, y0), b = Clip.Code(x1, y1);
        if ((a & b) != 0)
            return;
        if ((a | b) == 0)
        {
            C64.Screen.DrawLine((ulong)x0, (ulong)y0, (ulong)x1, (ulong)y1);
            return;
        }
        Clip.X0 = x0;
        Clip.Y0 = y0;
        Clip.X1 = x1;
        Clip.Y1 = y1;
        if (Clip.Line())
            C64.Screen.DrawLine((ulong)Clip.X0, (ulong)Clip.Y0, (ulong)Clip.X1, (ulong)Clip.Y1);
    }

    // One vertical line, cells and all.
    public static void Upright(long x, long top, long bottom, Colors color)
    {
        if (AddBox(x, top, x, bottom, color))
            Line(x, top, x, bottom);
    }

    // Two lines, each the other's mirror image across the column x: from
    // `from` to `to` pixels beside it.
    public static void Mirrored(long x, long from, long y0, long to, long y1)
    {
        Line(x - from, y0, x - to, y1);
        Line(x + from, y0, x + to, y1);
    }

    // Has this frame shown from the next video frame on (sky.asm switches the
    // buffers in the bottom border), and moves on to the other buffer. The
    // wait for that is in Ready: the rules and the instruments fill it.
    public static void End()
    {
        end_[Buffer] = next_;
        endDot_[Buffer] = nextDot_;
        Sky.Swapped = false;
        Sky.Picture = Buffer;
        Buffer ^= 1;
        C64.Screen.SetDrawBuffer(Buffer);
    }
}
