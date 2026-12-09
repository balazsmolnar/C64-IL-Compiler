namespace Beaconfall;

// The wireframe shapes. A vertex is (x, y, z) from the object's base point:
// x east and z north in steps of 4 units (-32..32, so a frame's rotation
// of them comes from small tables, see Structures), y up in units. An edge
// joins two of its shape's vertices (numbered from 0 for each shape).
static class Shapes
{
    public const uint Beacon = 0;
    public const uint Crate = 1;
    public const uint Wreck = 2;
    public const uint Arch = 3;

    public static readonly int[] VX =
    {
        // Beacon: a tapering three-legged mast, a lamp on top.
        0, 4, -4,   0, 2, -2,   0,
        // Crate: a 16-unit cube.
        -2, 2, 2, -2,   -2, 2, 2, -2,
        // Wreck: the barge Tallow, its hull, bow and broken mast.
        -5, 5, 5, -5,   -7, 7, 7, -7,   0,   0, 6,
        // Arch: two legs and a lintel, flat east to west.
        -12, -9, 9, 12,   -7, -5, 5, 7,
    };
    public static readonly int[] VZ =
    {
        5, -3, -3,   2, -1, -1,   0,
        -2, -2, 2, 2,   -2, -2, 2, 2,
        -20, -20, 16, 16,   -18, -18, 14, 14,   24,   -10, -4,
        0, 0, 0, 0,   0, 0, 0, 0,
    };
    public static readonly uint[] VY =
    {
        0, 0, 0,   150, 150, 150,   176,
        0, 0, 0, 0,   16, 16, 16, 16,
        0, 0, 0, 0,   20, 20, 20, 20,   12,   20, 60,
        0, 90, 90, 0,   0, 72, 72, 0,
    };
    public static readonly uint[] EA =
    {
        0, 1, 2,   3, 4, 5,   3, 4, 5,
        0, 1, 2, 3,   4, 5, 6, 7,   0, 1, 2, 3,
        0, 1, 2, 3,   4, 5, 6, 7,   0, 1, 2, 3,   2, 3, 6, 7,   9,
        0, 1, 2,   4, 5, 6,   0, 3,
    };
    public static readonly uint[] EB =
    {
        3, 4, 5,   4, 5, 3,   6, 6, 6,
        1, 2, 3, 0,   5, 6, 7, 4,   4, 5, 6, 7,
        1, 2, 3, 0,   5, 6, 7, 4,   4, 5, 6, 7,   8, 8, 8, 8,   10,
        1, 2, 3,   5, 6, 7,   4, 7,
    };

    // By shape: where its vertices and edges start, and how many.
    public static readonly uint[] FirstVertex = { 0, 7, 15, 26 };
    public static readonly uint[] VertexCount = { 7, 8, 11, 8 };
    public static readonly uint[] FirstEdge = { 0, 9, 21, 38 };
    public static readonly uint[] EdgeCount = { 9, 12, 17, 8 };

    // Its reach from the base point across the ground, its height, the
    // distance out to which it is drawn in full, and whether it is drawn
    // beyond that as one vertical line (out to Structures.Far), or not.
    public static readonly long[] Radius = { 24, 12, 100, 48 };
    public static readonly long[] Height = { 176, 16, 60, 90 };
    public static readonly long[] Detail = { 1000, 350, 1200, 1000 };
    public static readonly bool[] FarLine = { true, false, true, true };
    // Beyond this east-west or north-south it is not drawn at all
    // (Structures.Far for those with a far line, Detail for the rest).
    public static readonly long[] Range = { Structures.Far, 350, Structures.Far, Structures.Far };
}
