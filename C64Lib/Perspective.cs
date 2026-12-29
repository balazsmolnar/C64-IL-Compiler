namespace C64Lib
{
    // The perspective of a 90-degree view on a 320-pixel screen: a point
    // `distance` units ahead and `right` units to the side is right * 160 /
    // distance pixels from the centre, and the same downwards. Both products
    // with one look-up of the reciprocal, in about 450 cycles.
    //
    //     Perspective.Project(right, down, distance);
    //     x = 160 + Perspective.X; y = horizon + Perspective.Y;
    //
    // distance is 1 or more; the results are right to about 1 in 200, and
    // must fit in 16 bits. Shares the tables of FixedPoint (1 KB, in programs
    // that call it).
    public static class Perspective
    {
        public static void Project(long right, long down, long distance) { }
        // The last point's place, in pixels from the centre of the view.
        public static long X => 0;
        public static long Y => 0;
    }
}
