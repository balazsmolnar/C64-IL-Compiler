using C64Lib;

namespace Beaconfall;

// Everything standing on the plain: the six beacons, the wreck of the
// Tallow with the power cores strewn around it, arches to fly through, and
// something that got lost. Positions are from the centre of the map, where
// the flight starts, heading north.
static class Structures
{
    // Objects by number: first the beacons, then the cores.
    public const uint Beacons = 6;
    public const uint FirstCore = 6;
    public const uint Cores = 6;
    public const uint Wreck = 12;
    public const uint FirstArch = 13;
    public const uint Arches = 4;
    public const uint Teapot = 17;
    const uint Count = 18;

    public static long[] OffX =
    {
        0, -2400, 2600, -1800, 2200, 300,
        0, 0, 0, 0, 0, 0,                           // cores: see Scatter
        1200,
        -600, 1800, -2600, 400,
        -3900,
    };
    public static long[] OffZ =
    {
        1100, 1800, 2200, -2200, -1600, -3200,
        0, 0, 0, 0, 0, 0,
        900,
        1400, -400, 200, -1500,
        3900,
    };
    static readonly uint[] Kind =
    {
        Shapes.Beacon, Shapes.Beacon, Shapes.Beacon, Shapes.Beacon, Shapes.Beacon, Shapes.Beacon,
        Shapes.Core, Shapes.Core, Shapes.Core, Shapes.Core, Shapes.Core, Shapes.Core,
        Shapes.Wreck,
        Shapes.Arch, Shapes.Arch, Shapes.Arch, Shapes.Arch,
        Shapes.Teapot,
    };
    static readonly Colors[] ShapeColors = { Colors.Grey3, Colors.LightGreen, Colors.LightRed, Colors.Cyan, Colors.White };

    // Whether an object is there at all: a core is not once picked up.
    public static bool[] Present = new bool[Count];
    // Whether a beacon burns, and whether moths are at it.
    public static bool[] Lit = new bool[Beacons];
    public static bool[] Bitten = new bool[Beacons];

    // Nothing farther than this east-west or north-south is drawn.
    public const long Far = 4000;

    // Whether each object is in range and ahead, and which are checked next.
    static bool[] ahead_ = new bool[Count];
    static uint check_;

    // Everything in its place, the beacons dark.
    public static void Reset()
    {
        for (uint o = 0; o < Count; o++)
            Present[o] = true;
        for (uint b = 0; b < Beacons; b++)
            Lit[b] = Bitten[b] = false;
    }

    // The offsets of the cores: around the wreck on the first night, anywhere
    // later on.
    static readonly int[] NearX = { -18, 17, 27, -28, 38, -3 };     // in 8s
    static readonly int[] NearZ = { -18, 28, -13, 23, 10, 44 };

    public static void Scatter(bool anywhere)
    {
        for (uint i = 0; i < Cores; i++)
        {
            long x = OffX[Wreck] + (long)NearX[i] * 8, z = OffZ[Wreck] + (long)NearZ[i] * 8;
            if (anywhere)
            {
                x = (long)(ulong)C64.Random() * 20 - 2560;
                z = (long)(ulong)C64.Random() * 20 - 2560;
            }
            OffX[FirstCore + i] = x;
            OffZ[FirstCore + i] = z;
        }
    }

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

        check_ = (check_ + 1) & 3;
        turn_++;
        for (uint o = 0; o < Count; o++)
        {
            bool check = (o & 3) == check_;
            if (!Present[o] || !check && !ahead_[o])
                continue;
            uint shape = Kind[o];
            long dx = OffX[o] - Flight.X, dz = OffZ[o] - Flight.Z;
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
            View.Turn(dx, dz);
            long forward = View.Forward;
            long side = forward + radius;
            if (side <= View.Near)
                continue;
            side += radius;
            long right = View.Right;
            if (right > side || right < -side)
                continue;

            Colors color = ShapeColors[shape];
            if (shape == Shapes.Core)
                DrawCore(right, forward, o);
            else if (shape == Shapes.Beacon)
                DrawBeacon(right, forward, o);
            else if (forward <= Shapes.Detail[shape])
                DrawShape(shape, right, forward, color);
            else
                DrawFar(right, forward, Shapes.Height[shape], color);
        }
    }

    // A mast on three legs, a lamp on top; when it burns, a beam from the lamp
    // straight up, flickering.
    static void DrawBeacon(long right, long forward, uint b)
    {
        if (forward <= View.Near)
            return;
        View.Project(right, Flight.Height, forward);
        long x = View.ScreenX, foot = View.ScreenY;
        if (x < -40 || x > Clip.MaxX + 40)
            return;
        Perspective.Project(24, 176, forward);
        long width = Perspective.X, height = Perspective.Y, lamp = foot - height;
        bool lit = Lit[b];
        Colors color = !lit ? ShapeColors[Shapes.Beacon] : Bitten[b] && (check_ & 1) != 0 ? Colors.LightRed : Colors.Yellow;
        if (lit)
            Canvas.Upright(x, 0, lamp, color);
        if (width < 3)
        {
            Canvas.Upright(x, lamp, foot, color);
            return;
        }
        if (!Canvas.AddBox(x - width, lamp, x + width, foot, color))
            return;
        long top = lamp + (height >> 3), half = width >> 1;
        Canvas.Mirrored(x, width, foot, half, top);
        Canvas.Line(x, foot, x, lamp);
        Canvas.Line(x - half, top, x + half, top);
        Canvas.Mirrored(x, half, top, 0, lamp);
    }

    // A power core: a crystal turning over the ground.
    static uint turn_;

    static void DrawCore(long right, long forward, uint o)
    {
        if (forward <= View.Near)
            return;
        View.Project(right, Flight.Height - 22, forward);
        long x = View.ScreenX, y = View.ScreenY, size = View.Size(18, forward);
        if (size < 2)
            size = 2;
        long wide = size - (size >> 2);
        if (!Canvas.AddBox(x - wide, y - size, x + wide, y + size, Colors.LightGreen))
            return;
        if (size > 3)
        {
            Canvas.Mirrored(x, 0, y - size, wide, y);
            Canvas.Mirrored(x, wide, y, 0, y + size);
            if (size < 8)
                return;
            // The edge in front goes round from right to left.
            long front = x - wide + ((wide >> 2) * (long)(ulong)((turn_ + o) & 7));
            Canvas.Line(x, y - size, front, y);
            Canvas.Line(front, y, x, y + size);
        }
        else
            Canvas.Line(x, y - size, x, y + size);
    }

    // A far object: a vertical line, its base to its top.
    static void DrawFar(long right, long forward, long height, Colors color)
    {
        View.Project(right, Flight.Height, forward);
        long bottom = View.ScreenY;
        Canvas.Upright(View.ScreenX, bottom - View.Size(height, forward), bottom, color);
    }

    static void DrawShape(uint shape, long right, long forward, Colors color)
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
        if (all != 0 || left > rightmost || !Canvas.Add(left, top >> 3, rightmost + 1 - left, (bottom >> 3) + 1 - (top >> 3), color))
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
                Canvas.Line(vertexX_[a], vertexY_[a], vertexX_[b], vertexY_[b]);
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
}
