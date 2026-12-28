namespace Beaconfall;

// Clips the line (X0, Y0)-(X1, Y1) to the view (0..MaxX, 0..MaxY), in place.
// Where it crosses an edge is found by halving: only additions and shifts,
// so 16-bit coordinates never overflow (an intersection through a product of
// two differences would).
static class Clip
{
    public const long MaxX = 319;
    public const long MaxY = 167;

    public static long X0, Y0, X1, Y1;

    // Where a point is: 0 in the view, else a bit for each edge it is beyond.
    public static uint Code(long x, long y)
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

    // For a line with an end outside the view, but not both beyond the same
    // edge. False when it misses the view all the same.
    public static bool Line()
    {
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

    // Moves (X0, Y0) along the line into the view: first to the top or bottom
    // edge if it is beyond that, then to the left or right one.
    static bool ClipStart()
    {
        if (Y0 < 0)
        {
            X0 = Crossing(X0, Y0, X1, Y1);
            Y0 = 0;
        }
        else if (Y0 > MaxY)
        {
            X0 = Crossing(X0, MaxY - Y0, X1, MaxY - Y1);
            Y0 = MaxY;
        }

        if (X0 < 0)
        {
            if (X1 < 0)
                return false;
            Y0 = Crossing(Y0, X0, Y1, X1);
            X0 = 0;
        }
        else if (X0 > MaxX)
        {
            if (X1 > MaxX)
                return false;
            Y0 = Crossing(Y0, MaxX - X0, Y1, MaxX - X1);
            X0 = MaxX;
        }
        return Y0 >= 0 && Y0 <= MaxY;
    }

    // Between a point at distance outside (below 0) from an edge and one at
    // distance inside (0 or more), with a and b as their other coordinate:
    // that coordinate where the line between them is on the edge.
    static long Crossing(long a, long outside, long b, long inside)
    {
        for (;;)
        {
            long distance = (outside + inside) >> 1, middle = (a + b) >> 1;
            if (distance == 0)
                return middle;
            if (distance > 0)
            {
                inside = distance;
                b = middle;
            }
            else
            {
                if (distance == outside)
                    return b;           // they are next to each other
                outside = distance;
                a = middle;
            }
        }
    }
}
