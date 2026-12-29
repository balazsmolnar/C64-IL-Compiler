using C64Lib;

namespace Beaconfall;

// Explosions: six splinters flying apart from a point.
static class Blasts
{
    const uint Max = 2;
    const uint Length = 28;             // ticks
    static long[] x_ = new long[Max];
    static long[] height_ = new long[Max];
    static long[] z_ = new long[Max];
    static uint[] age_ = new uint[Max];     // Length: over
    static uint next_;

    public static void Reset()
    {
        for (uint i = 0; i < Max; i++)
            age_[i] = Length;
    }

    public static void Add(long x, long height, long z)
    {
        x_[next_] = x;
        height_[next_] = height;
        z_[next_] = z;
        age_[next_] = 0;
        next_ ^= 1;
        Audio.Play(AudioIds.FxBlast);
    }

    public static void Step(uint ticks)
    {
        for (uint i = 0; i < Max; i++)
        {
            uint age = age_[i] + ticks;
            age_[i] = age > Length ? Length : age;
        }
    }

    public static void Draw()
    {
        for (uint i = 0; i < Max; i++)
        {
            uint age = age_[i];
            if (age >= Length)
                continue;
            if (!View.Middle(x_[i], z_[i], height_[i], 2000))
                continue;
            long x = View.ScreenX, y = View.ScreenY;
            long outer = View.Size(20 + (long)(ulong)age * 3, View.Forward);
            if (outer > 70)
                outer = 70;
            if (outer < 4)
                outer = 4;
            Colors color = age < 8 ? Colors.White : age < 18 ? Colors.Yellow : Colors.Orange;
            if (!Canvas.AddBox(x - outer, y - outer, x + outer, y + outer, color))
                continue;
            long inner = age < 8 ? 0 : outer >> 1, tilt = outer >> 1, start = inner >> 1;
            Canvas.Mirrored(x, inner, y - start, outer, y - tilt);
            Canvas.Mirrored(x, inner, y + start, outer, y + tilt);
            Canvas.Line(x, y - inner, x, y - outer);
            Canvas.Line(x, y + inner, x, y + outer);
        }
    }
}
