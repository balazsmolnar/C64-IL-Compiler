namespace C64Lib
{
    // Multiplying by a fraction, the operation fixed-point 3D is made of
    // (rotating by a sine, dividing by a distance through a table of
    // reciprocals). value * fraction in C# is cut to 16 bits, so it has to be
    // kept small and shifted down afterwards; these keep all 24 bits of the
    // product inside, so any value will do, in about 200 cycles. The result
    // is rounded toward 0.
    //
    // A program that calls either gets 1 KB of tables (asm/helper/division.asm).
    public static class FixedPoint
    {
        // value * fraction / 256, for a fraction of 0 to 255.
        public static long Scale256(long value, uint fraction) => 0;
        // value * fraction / 128, for a fraction of -127 to 127.
        public static long Scale128(long value, int fraction) => 0;
    }
}
