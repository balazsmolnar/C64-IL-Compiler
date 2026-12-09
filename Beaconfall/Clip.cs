namespace Beaconfall;

// Clips the line (X0, Y0)-(X1, Y1) to the view (0..MaxX, 0..MaxY), in place.
// Midpoint subdivision: only additions and shifts, so 16-bit coordinates
// never overflow (an intersection through a product of two differences
// would). An outside end is moved halfway toward the other end at a time:
// while the half next to it lies entirely beyond one edge (both ends share
// an outcode bit) that half is dropped, otherwise the other half is.
static class Clip
{
    public const long MaxX = 319;
    public const long MaxY = 167;

    public static long X0, Y0, X1, Y1;

    static uint Code(long x, long y)
    {
        uint code = 0;
        if (x < 0)
            code = 1;
        else if (x > MaxX)
            code = 2;
        if (y < 0)
            code |= 4;
        else if (y > MaxY)
            code |= 8;
        return code;
    }

    // False when nothing of the line is in the view.
    public static bool Line()
    {
        uint code0 = Code(X0, Y0), code1 = Code(X1, Y1);
        if ((code0 | code1) == 0)
            return true;                // all in view
        if ((code0 & code1) != 0)
            return false;               // all beyond one edge
        if (!ClipStart())
            return false;
        Swap();
        bool visible = ClipStart();
        Swap();
        return visible;
    }

    static void Swap()
    {
        long x = X0, y = Y0;
        X0 = X1; Y0 = Y1;
        X1 = x; Y1 = y;
    }

    // Moves (X0, Y0) to the first point of the line in the view.
    static bool ClipStart()
    {
        uint codeA = Code(X0, Y0);
        if (codeA == 0)
            return true;
        long ax = X0, ay = Y0, bx = X1, by = Y1;
        for (;;)
        {
            long dx = bx - ax, dy = by - ay;
            if (dx >= -1 && dx <= 1 && dy >= -1 && dy <= 1)
                break;
            long mx = (ax + bx) >> 1, my = (ay + by) >> 1;
            uint codeM = Code(mx, my);
            if ((codeA & codeM) != 0)
            {
                ax = mx; ay = my; codeA = codeM;
            }
            else
            {
                bx = mx; by = my;
            }
        }
        if (codeA == 0)
        {
            X0 = ax; Y0 = ay;
            return true;
        }
        if (Code(bx, by) == 0)
        {
            X0 = bx; Y0 = by;
            return true;
        }
        return false;
    }
}
