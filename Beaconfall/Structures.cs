using C64Lib;

namespace Beaconfall;

// Everything standing on the plain: the six beacons, the wreck of the
// Tallow with the power cores strewn around it, and arches to steer by.
// Positions are from the centre of the map, (32768, 32768), where the
// flight starts, heading north.
static class Structures
{
    static readonly long[] OffX =
    {
        0, -2400, 2600, -1800, 2200, 300,           // beacons
        1200,                                       // the wreck
        1050, 1330, 1420, 980, 1500, 1180,          // cores
        -600, 1800, -2600, 400,                     // arches
    };
    static readonly long[] OffZ =
    {
        700, 1800, 2200, -2200, -1600, -3200,
        900,
        760, 1120, 800, 1080, 980, 1250,
        1400, -400, 200, -1500,
    };
    static readonly uint[] Kind =
    {
        Shapes.Beacon, Shapes.Beacon, Shapes.Beacon, Shapes.Beacon, Shapes.Beacon, Shapes.Beacon,
        Shapes.Wreck,
        Shapes.Crate, Shapes.Crate, Shapes.Crate, Shapes.Crate, Shapes.Crate, Shapes.Crate,
        Shapes.Arch, Shapes.Arch, Shapes.Arch, Shapes.Arch,
    };
    const uint Count = 17;

    // Nothing farther than this east-west or north-south is drawn.
    public const long Far = 4000;

    // Whether each object is in range and ahead, and which are checked next.
    static bool[] ahead_ = new bool[Count];
    static uint check_;

    // A shape's vertices are at most Middle steps of 4 units from its base
    // point: entry Middle + k is k steps east (or north) turned by the yaw,
    // the k * 4 * cos and k * 4 * sin of stepsYaw_.
    const uint Middle = 24;
    static int[] cosSteps_ = new int[2 * Middle + 1];
    static int[] sinSteps_ = new int[2 * Middle + 1];
    static uint stepsYaw_ = 1;          // not the starting yaw: built at once

    // A shape's vertices on the screen, and where each is (Clip.Code), or
    // Behind.
    const uint MaxVertices = 16;
    const uint Behind = 16;
    static long[] vertexX_ = new long[MaxVertices];
    static long[] vertexY_ = new long[MaxVertices];
    static uint[] vertexCode_ = new uint[MaxVertices];

    public static void Draw()
    {
        int cos = Trig.Cos(Flight.Yaw), sin = Trig.Sin(Flight.Yaw);

        // The heading to the nearest eighth of a turn, as a direction east
        // and north of -1, 0 or 1 (unscaled: a diagonal is sqrt(2) long).
        // It is within 22.5 degrees of the heading, and the view reaches 45
        // from that: nothing behind it (by more than its radius) is in
        // view, which only takes additions to see. That is 22.5 degrees to
        // spare, as much as the craft turns in 4 frames: so each object is
        // checked every fourth frame only.
        uint octant = ((Flight.Yaw + 16) >> 5) & 7;
        int axisEast = octant == 0 || octant == 4 ? 0 : octant < 4 ? 1 : -1;
        int axisNorth = octant == 2 || octant == 6 ? 0 : octant < 2 || octant > 6 ? 1 : -1;

        long baseX = (long)(Flight.X - 32768), baseZ = (long)(Flight.Z - 32768);
        check_ = (check_ + 1) & 3;
        for (uint o = 0; o < Count; o++)
        {
            bool check = (o & 3) == check_;
            if (!check && !ahead_[o])
                continue;
            uint shape = Kind[o];
            long dx = OffX[o] - baseX, dz = OffZ[o] - baseZ;
            long radius = Shapes.Radius[shape];
            if (check)
            {
                ahead_[o] = false;
                long range = Shapes.Range[shape];
                if (dx > range || dx < -range || dz > range || dz < -range)
                    continue;
                long along = radius + radius;
                if (axisEast > 0)
                    along += dx;
                else if (axisEast < 0)
                    along -= dx;
                if (axisNorth > 0)
                    along += dz;
                else if (axisNorth < 0)
                    along -= dz;
                if (along < 0)
                    continue;
                ahead_[o] = true;
            }

            // Turned by the yaw. In view: ahead, and at most as far to the
            // side.
            long forward = FixedPoint.Scale128(dx, sin) + FixedPoint.Scale128(dz, cos);
            long side = forward + radius;
            if (side <= View.Near)
                continue;
            side += radius;
            long right = FixedPoint.Scale128(dx, cos) - FixedPoint.Scale128(dz, sin);
            if (right > side || right < -side)
                continue;

            if (forward <= Shapes.Detail[shape])
                DrawShape(shape, right, forward);
            else if (Shapes.FarLine[shape])
                DrawFar(right, forward, Shapes.Height[shape]);
        }
    }

    // A far object: a vertical line, its base to its top.
    static void DrawFar(long right, long forward, long height)
    {
        View.Project(right, Flight.Height, forward);
        long x = View.ScreenX, bottom = View.ScreenY;
        if (x < 0 || x > Clip.MaxX)
            return;
        View.Project(right, Flight.Height - height, forward);
        long top = View.ScreenY;
        if (bottom < 0 || top > Clip.MaxY)
            return;
        if (top < 0)
            top = 0;
        if (bottom > Clip.MaxY)
            bottom = Clip.MaxY;
        uint column = (uint)(x >> 3);
        if (AddCells(column, (uint)top, column, (uint)bottom))
            C64.Screen.DrawLine((ulong)x, (ulong)top, (ulong)x, (ulong)bottom);
    }

    static void DrawShape(uint shape, long right, long forward)
    {
        if (Flight.Yaw != stepsYaw_)
            BuildSteps();
        // The part of the view the vertices span (columns of cells, rows of
        // pixels): what is drawn lies in it.
        uint left = 39, rightmost = 0, top = (uint)Clip.MaxY, bottom = 0;
        uint all = 15;
        uint first = Shapes.FirstVertex[shape];
        uint count = Shapes.VertexCount[shape];
        for (uint v = 0; v < count; v++)
        {
            uint east = (uint)(Shapes.VX[first + v] + (int)Middle), north = (uint)(Shapes.VZ[first + v] + (int)Middle);
            long f = forward + sinSteps_[east] + cosSteps_[north];
            if (f <= View.Near)
            {
                vertexCode_[v] = Behind;
                all = 0;
                continue;
            }
            View.Project(right + cosSteps_[east] - sinSteps_[north], Flight.Height - (long)Shapes.VY[first + v], f);
            long x = View.ScreenX, y = View.ScreenY;
            uint code = Clip.Code(x, y);
            vertexX_[v] = x;
            vertexY_[v] = y;
            vertexCode_[v] = code;
            all &= code;
            if (code != 0)
            {
                if (x < 0) x = 0;
                else if (x > Clip.MaxX) x = Clip.MaxX;
                if (y < 0) y = 0;
                else if (y > Clip.MaxY) y = Clip.MaxY;
            }
            uint column = (uint)(x >> 3), row = (uint)y;
            if (column < left) left = column;
            if (column > rightmost) rightmost = column;
            if (row < top) top = row;
            if (row > bottom) bottom = row;
        }
        // All of it beyond one edge, or behind.
        if (all != 0 || left > rightmost || !AddCells(left, top, rightmost, bottom))
            return;

        // An edge with an end behind the craft is dropped.
        uint edge = Shapes.FirstEdge[shape];
        uint end = edge + Shapes.EdgeCount[shape];
        for (; edge < end; edge++)
        {
            uint a = Shapes.EA[edge], b = Shapes.EB[edge];
            uint codeA = vertexCode_[a], codeB = vertexCode_[b];
            if ((codeA | codeB) == 0)
                C64.Screen.DrawLine((ulong)vertexX_[a], (ulong)vertexY_[a], (ulong)vertexX_[b], (ulong)vertexY_[b]);
            else if (((codeA | codeB) & Behind) == 0 && (codeA & codeB) == 0)
            {
                Clip.X0 = vertexX_[a];
                Clip.Y0 = vertexY_[a];
                Clip.X1 = vertexX_[b];
                Clip.Y1 = vertexY_[b];
                if (Clip.Line())
                    C64.Screen.DrawLine((ulong)Clip.X0, (ulong)Clip.Y0, (ulong)Clip.X1, (ulong)Clip.Y1);
            }
        }
    }

    // The sums are in 256ths: 4 / 128 of cos is 8 of them.
    static void BuildSteps()
    {
        stepsYaw_ = Flight.Yaw;
        long cos = (long)Trig.Cos(stepsYaw_) << 3, sin = (long)Trig.Sin(stepsYaw_) << 3;
        long cosSum = 0, sinSum = 0;
        for (uint k = 0; k <= Middle; k++)
        {
            int c = (int)(cosSum >> 8), s = (int)(sinSum >> 8);
            cosSteps_[Middle + k] = c;
            cosSteps_[Middle - k] = -c;
            sinSteps_[Middle + k] = s;
            sinSteps_[Middle - k] = -s;
            cosSum += cos;
            sinSum += sin;
        }
    }

    // Records the cells from one column to another, and from one row of
    // pixels to another.
    static bool AddCells(uint left, uint top, uint right, uint bottom)
    {
        top >>= 3;
        return EraseList.Add(left, top, right + 1 - left, (bottom >> 3) + 1 - top);
    }
}
