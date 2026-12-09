namespace Beaconfall;

// Angles are bytes: 256 to a full turn (64 = 90 degrees). Sines are scaled
// by 64, so a product with one is shifted back down by 6.
static class Trig
{
    // 64 * sin(i * 90 / 64 degrees), i = 0..64: a quarter wave.
    static readonly uint[] Quarter =
    {
        0, 2, 3, 5, 6, 8, 9, 11, 12, 14, 16, 17, 19, 20, 22, 23, 24, 26, 27, 29, 30, 32,
        33, 34, 36, 37, 38, 39, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54,
        55, 56, 56, 57, 58, 59, 59, 60, 60, 61, 61, 62, 62, 62, 63, 63, 63, 64, 64, 64,
        64, 64, 64,
    };

    public static long Sin(uint angle)
    {
        uint i = angle & 63;
        if ((angle & 64) != 0)
            i = 64 - i;
        long value = Quarter[i];
        return (angle & 128) != 0 ? -value : value;
    }

    public static long Cos(uint angle) => Sin(angle + 64);
}
