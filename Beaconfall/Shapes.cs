namespace Beaconfall;

// What stands on the plain. The beacon and the core look the same from all
// sides, and are drawn flat (Structures); the others are wireframes. A vertex
// is (x, y, z) from the object's base point: x east and z north in steps of 4
// units (-24..24, so a frame's rotation of them comes from small tables, see
// Structures), y up in units. An edge joins two of its shape's vertices
// (numbered from 0 for each shape).
static class Shapes
{
    public const uint Beacon = 0;
    public const uint Core = 1;
    public const uint Wreck = 2;
    public const uint Arch = 3;
    public const uint Teapot = 4;

    public static readonly int[] VX =
    {
        // Wreck: the barge Tallow, its hull, bow and broken mast.
        -5, 5, 5, -5,   -7, 7, 7, -7,   0,   0, 6,
        // Arch: two legs and a lintel, flat east to west.
        -12, -9, 9, 12,   -7, -5, 5, 7,
        // Teapot: body, lid, spout, handle.
        -4, 4, 6, -6,   0,   11,   -10,
    };
    public static readonly int[] VZ =
    {
        -20, -20, 16, 16,   -18, -18, 14, 14,   24,   -10, -4,
        0, 0, 0, 0,   0, 0, 0, 0,
        0, 0, 0, 0,   0,   0,   0,
    };
    public static readonly uint[] VY =
    {
        0, 0, 0, 0,   20, 20, 20, 20,   12,   20, 60,
        0, 90, 90, 0,   0, 72, 72, 0,
        0, 0, 32, 32,   46,   36,   20,
    };
    public static readonly uint[] EA =
    {
        0, 1, 2, 3,   4, 5, 6, 7,   0, 1, 2, 3,   2, 3, 6, 7,   9,
        0, 1, 2,   4, 5, 6,   0, 3,
        0, 1, 2, 3,   3, 2,   1, 2,   3, 6,
    };
    public static readonly uint[] EB =
    {
        1, 2, 3, 0,   5, 6, 7, 4,   4, 5, 6, 7,   8, 8, 8, 8,   10,
        1, 2, 3,   5, 6, 7,   4, 7,
        1, 2, 3, 0,   4, 4,   5, 5,   6, 0,
    };

    // By shape: where its vertices and edges start, and how many.
    public static readonly uint[] FirstVertex = { 0, 0, 0, 11, 19 };
    public static readonly uint[] VertexCount = { 0, 0, 11, 8, 7 };
    public static readonly uint[] FirstEdge = { 0, 0, 0, 17, 25 };
    public static readonly uint[] EdgeCount = { 0, 0, 17, 8, 10 };

    // Its reach from the base point across the ground, its height, the
    // distance out to which it is drawn in full; beyond that it is one
    // vertical line.
    public static readonly long[] Radius = { 24, 12, 100, 48, 44 };
    public static readonly long[] Height = { 176, 16, 60, 90, 46 };
    public static readonly long[] Detail = { 0, 0, 700, 700, 700 };
    // Beyond this east-west or north-south it is not drawn at all.
    public static readonly long[] Range = { Structures.Far, 1600, Structures.Far, 2800, 1500 };
}
