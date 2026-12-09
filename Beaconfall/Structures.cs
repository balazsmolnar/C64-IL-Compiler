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

    // k steps of 4 units east or north (k = 0..32) turned by the yaw: the
    // (k * 4 * cos) >> 6 and (k * 4 * sin) >> 6 of this frame.
    static long[] cosSteps_, sinSteps_;
    static uint stepsYaw_;              // the yaw they are for
    // A shape's vertices on the screen, and whether each could be projected.
    static long[] vertexX_, vertexY_;
    static bool[] vertexShown_;
    const uint MaxVertices = 16;

    public static void Init()
    {
        cosSteps_ = new long[33];
        sinSteps_ = new long[33];
        stepsYaw_ = 1;                  // not the starting yaw: built at once
        vertexX_ = new long[MaxVertices];
        vertexY_ = new long[MaxVertices];
        vertexShown_ = new bool[MaxVertices];
    }

    public static void Draw()
    {
        long cos = Trig.Cos(Flight.Yaw), sin = Trig.Sin(Flight.Yaw);
        if (Flight.Yaw != stepsYaw_)
        {
            stepsYaw_ = Flight.Yaw;
            long cosSum = 0, sinSum = 0;
            for (uint k = 0; k <= 32; k++)
            {
                cosSteps_[k] = cosSum >> 4;
                sinSteps_[k] = sinSum >> 4;
                cosSum += cos;
                sinSum += sin;
            }
        }

        // The heading to the nearest eighth of a turn, as a direction east
        // and north of -1, 0 or 1 (unscaled: a diagonal is sqrt(2) long).
        // It is within 22.5 degrees of the heading, and the view reaches
        // at most 56 degrees from that (45, and the corners when rolled):
        // nothing behind it (by more than its radius) is in view, which
        // only takes additions to see.
        uint octant = ((Flight.Yaw + 16) >> 5) & 7;
        long axisEast = octant == 0 || octant == 4 ? 0 : octant < 4 ? 1 : -1;
        long axisNorth = octant == 2 || octant == 6 ? 0 : octant < 2 || octant > 6 ? 1 : -1;

        long baseX = (long)(Flight.X - 32768), baseZ = (long)(Flight.Z - 32768);
        for (uint o = 0; o < Count; o++)
        {
            uint shape = Kind[o];
            long dx = OffX[o] - baseX, dz = OffZ[o] - baseZ;
            // -range <= dx, dz <= range: dx + range at most twice range, unsigned.
            long range = Shapes.Range[shape];
            ulong span = (ulong)(range + range);
            if ((ulong)(dx + range) > span || (ulong)(dz + range) > span)
                continue;
            long along = 0;
            if (axisEast > 0)
                along = dx;
            else if (axisEast < 0)
                along = -dx;
            if (axisNorth > 0)
                along += dz;
            else if (axisNorth < 0)
                along -= dz;
            if (along < -2 * Shapes.Radius[shape])
                continue;
            // Turned by the yaw. Near, exactly; farther, to 8 units (an
            // eighth of the offset, so the products stay within 16 bits).
            long right, forward;
            if (dx < 512 && dx > -512 && dz < 512 && dz > -512)
            {
                right = ((dx * cos) >> 6) - ((dz * sin) >> 6);
                forward = ((dx * sin) >> 6) + ((dz * cos) >> 6);
            }
            else
            {
                long ex = dx >> 3, ez = dz >> 3;
                right = ((ex * cos) >> 3) - ((ez * sin) >> 3);
                forward = ((ex * sin) >> 3) + ((ez * cos) >> 3);
            }

            long radius = Shapes.Radius[shape];
            if (forward + radius <= View.Near)
                continue;
            // The view is 90 degrees wide, and its corners reach half as
            // far again when it is rolled 45 degrees.
            long side = radius;
            if (forward > 0)
                side += forward + (forward >> 1);
            if (right > side || right < -side)
                continue;

            if (forward <= Shapes.Detail[shape])
                DrawShape(shape, right, forward);
            else if (Shapes.FarLine[shape])
                DrawFar(right, forward, Shapes.Height[shape]);
        }
    }

    // A far object: a vertical line, its base to its top (one projection:
    // View.ProjectAgain gives the top).
    static void DrawFar(long right, long forward, long height)
    {
        if (!View.Project(right, Flight.Height, forward))
            return;
        long x0 = View.ScreenX, y0 = View.ScreenY;
        if (View.ProjectAgain(Flight.Height - height))
            AddClipped(x0, y0, View.ScreenX, View.ScreenY);
    }

    static void DrawShape(uint shape, long right, long forward)
    {
        uint first = Shapes.FirstVertex[shape];
        uint count = Shapes.VertexCount[shape];
        for (uint v = 0; v < count; v++)
        {
            int east = Shapes.VX[first + v], north = Shapes.VZ[first + v];
            long r = right + Steps(east, cosSteps_) - Steps(north, sinSteps_);
            long f = forward + Steps(east, sinSteps_) + Steps(north, cosSteps_);
            bool shown = View.Project(r, Flight.Height - (long)Shapes.VY[first + v], f);
            vertexShown_[v] = shown;
            vertexX_[v] = View.ScreenX;
            vertexY_[v] = View.ScreenY;
        }
        // An edge is drawn when both its ends could be projected (one
        // behind the craft, or far off to the side, drops it).
        uint edge = Shapes.FirstEdge[shape];
        uint end = edge + Shapes.EdgeCount[shape];
        for (; edge < end; edge++)
        {
            uint a = Shapes.EA[edge], b = Shapes.EB[edge];
            if (vertexShown_[a] && vertexShown_[b])
                AddClipped(vertexX_[a], vertexY_[a], vertexX_[b], vertexY_[b]);
        }
    }

    // k steps (negative: the other way) from the table.
    static long Steps(int k, long[] table)
    {
        if (k >= 0)
            return table[k];
        return -table[-k];
    }

    static void AddClipped(long x0, long y0, long x1, long y1)
    {
        Clip.X0 = x0;
        Clip.Y0 = y0;
        Clip.X1 = x1;
        Clip.Y1 = y1;
        if (Clip.Line())
            LineList.Add((ulong)Clip.X0, (uint)Clip.Y0, (ulong)Clip.X1, (uint)Clip.Y1);
    }
}
