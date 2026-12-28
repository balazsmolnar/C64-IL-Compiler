namespace Beaconfall;

// Angles are bytes: 256 to a full turn (64 = 90 degrees). Sines are -127 to
// 127, the fractions FixedPoint.Scale128 multiplies by.
static class Trig
{
    // 127 * sin(i * 90 / 64 degrees), i = 0..64: a quarter wave.
    static readonly int[] Quarter =
    {
        0, 3, 6, 9, 12, 16, 19, 22, 25, 28, 31, 34, 37, 40, 43, 46, 49,
        51, 54, 57, 60, 63, 65, 68, 71, 73, 76, 78, 81, 83, 85, 88, 90, 92,
        94, 96, 98, 100, 102, 104, 106, 107, 109, 111, 112, 113, 115, 116, 117, 118, 120,
        121, 122, 122, 123, 124, 125, 125, 126, 126, 126, 127, 127, 127, 127,
    };

    public static int Sin(uint angle)
    {
        uint i = angle & 63;
        if ((angle & 64) != 0)
            i = 64 - i;
        int value = Quarter[i];
        return (angle & 128) != 0 ? -value : value;
    }

    public static int Cos(uint angle) => Sin(angle + 64);
}
