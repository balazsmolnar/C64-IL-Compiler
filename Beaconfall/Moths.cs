using C64Lib;

namespace Beaconfall;

// The moths: they come out of the dark for the light. A thief settles on a
// burning beacon and drinks it until it goes out; a hunter goes for the
// skimmer. A queen, now and then, is a thief that takes four bolts.
//
// They are drawn flat, always facing the craft: only their middle and their
// size are projected.
static class Moths
{
    public const uint Max = 4;
    public const uint None = 0;
    public const uint Thief = 1;
    public const uint Hunter = 2;
    public const uint Queen = 3;

    public static uint[] Kind = new uint[Max];
    public static long[] X = new long[Max];     // from the centre of the map, as Structures.OffX
    public static long[] Z = new long[Max];
    static long[] height_ = new long[Max];
    static uint[] target_ = new uint[Max];      // a beacon
    static uint[] life_ = new uint[Max];
    static bool[] settled_ = new bool[Max];

    // Where each is on the screen, and half its width there; 0: out of view.
    static long[] screenX_ = new long[Max];
    static long[] screenY_ = new long[Max];
    static long[] size_ = new long[Max];

    static uint wing_;
    static uint speed_;                 // quarter units a tick
    // Ticks each beacon has been drunk from.
    static ulong[] drunk_ = new ulong[Structures.Beacons];
    const ulong Thirst = 550;

    public static void Reset(uint night)
    {
        for (uint i = 0; i < Max; i++)
        {
            Kind[i] = None;
            size_[i] = 0;
        }
        for (uint b = 0; b < Structures.Beacons; b++)
            drunk_[b] = 0;
        speed_ = night > 6 ? 16 : 9 + night;
    }

    // How many there are.
    public static uint Count()
    {
        uint count = 0;
        for (uint i = 0; i < Max; i++)
            if (Kind[i] != None)
                count++;
        return count;
    }

    // One more, out of the dark. A thief needs a beacon that burns.
    public static void Hatch(uint kind)
    {
        uint i = 0;
        while (Kind[i] != None)
            if (++i == Max)
                return;
        uint target = 0;
        if (kind != Hunter)
        {
            target = FindLight();
            if (target == Structures.Beacons)
                kind = Hunter;
        }
        long x, z;
        if (kind == Hunter)
        {
            x = Flight.X;
            z = Flight.Z;
        }
        else
        {
            x = Structures.OffX[target];
            z = Structures.OffZ[target];
        }
        uint side = C64.Random();
        const long Away = 1300;
        if ((side & 1) != 0) x += Away; else x -= Away;
        if ((side & 2) != 0) z += Away; else z -= Away;
        X[i] = x;
        Z[i] = z;
        height_[i] = 140;
        target_[i] = target;
        life_[i] = kind == Queen ? 4u : 1u;
        settled_[i] = false;
        size_[i] = 0;
        Kind[i] = kind;
    }

    // A burning beacon, starting from any; Beacons if there is none.
    static uint FindLight()
    {
        uint b = C64.Random() & 3;
        for (uint n = 0; n < Structures.Beacons; n++)
        {
            if (Structures.Lit[b])
                return b;
            if (++b == Structures.Beacons)
                b = 0;
        }
        return Structures.Beacons;
    }

    public static void Step(uint ticks)
    {
        wing_ += ticks;
        for (uint b = 0; b < Structures.Beacons; b++)
            Structures.Bitten[b] = false;
        for (uint i = 0; i < Max; i++)
        {
            uint kind = Kind[i];
            if (kind == None)
                continue;
            if (kind == Hunter)
                Hunt(i, ticks);
            else
                Steal(i, ticks);
        }
    }

    static void Hunt(uint i, uint ticks)
    {
        long x = Flight.X, z = Flight.Z;
        bool there = Fly(i, x, z, ticks);
        if (height_[i] > Flight.Height + 6)
            height_[i] -= (long)(ulong)ticks;
        else if (height_[i] < Flight.Height - 6)
            height_[i] += (long)(ulong)ticks;
        if (!there)
            return;
        Burst(i);
        Game.Damage(10);
        Radio.Say("Moth in the windscreen!");
    }

    static void Steal(uint i, uint ticks)
    {
        uint b = target_[i];
        if (!Structures.Lit[b])
        {
            b = FindLight();
            if (b == Structures.Beacons)
            {
                Kind[i] = Hunter;       // no light left: the skimmer has one
                return;
            }
            target_[i] = b;
            settled_[i] = false;
        }
        if (!settled_[i])
        {
            settled_[i] = Fly(i, Structures.OffX[b], Structures.OffZ[b], ticks);
            if (settled_[i])
            {
                Audio.Play(AudioIds.FxAlarm);
                Radio.Say("MOTHS at a beacon! Look for the red blink.");
            }
            return;
        }
        Structures.Bitten[b] = true;
        drunk_[b] += ticks;
        if (drunk_[b] < Thirst)
            return;
        drunk_[b] = 0;
        Game.GoOut(b);
    }

    // Toward (x, z) in one of eight directions, which makes a moth of it.
    // True when it is there.
    static bool Fly(uint i, long x, long z, uint ticks)
    {
        long dx = x - X[i], dz = z - Z[i];
        long east = dx < 0 ? -dx : dx, north = dz < 0 ? -dz : dz;
        if (east < 40 && north < 40)
            return true;
        long step = (long)(speed_ * (ulong)ticks >> 2);
        if (east > north + north)
            north = 0;
        else if (north > east + east)
            east = 0;
        else
            step -= step >> 2;
        if (east != 0)
            X[i] += dx < 0 ? -step : step;
        if (north != 0)
            Z[i] += dz < 0 ? -step : step;
        return false;
    }

    public static bool Seen(uint i) => size_[i] != 0;

    // The moth a bolt fired now would hit, if any: near the sights, and not
    // too far. Else Max.
    public static uint InSights()
    {
        for (uint i = 0; i < Max; i++)
        {
            long size = size_[i];
            if (size == 0)
                continue;
            size += 9;
            long dx = screenX_[i] - 160, dy = screenY_[i] - 84;
            if (dx < size && dx > -size && dy < size && dy > -size)
                return i;
        }
        return Max;
    }

    // Hit. True if that was the end of it.
    public static bool Hit(uint i)
    {
        if (--life_[i] != 0)
            return false;
        if (settled_[i] && Kind[i] != Hunter)
            drunk_[target_[i]] = 0;
        Burst(i);
        return true;
    }

    static void Burst(uint i)
    {
        Blasts.Add(X[i], height_[i], Z[i]);
        Kind[i] = None;
        size_[i] = 0;
    }

    // All of them at once: day breaks.
    public static void Scorch()
    {
        for (uint i = 0; i < Max; i++)
            if (Kind[i] != None)
                Burst(i);
    }

    const long Sight = 1500;

    public static void Draw()
    {
        for (uint i = 0; i < Max; i++)
        {
            size_[i] = 0;
            uint kind = Kind[i];
            if (kind == None)
                continue;
            // It bobs as it flies.
            uint bob = (wing_ + (i << 4)) & 31;
            if (bob > 16)
                bob = 32 - bob;
            if (!View.Middle(X[i], Z[i], height_[i] + bob, Sight))
                continue;
            long x = View.ScreenX, y = View.ScreenY;
            long size = View.Size(kind == Queen ? 60 : 30, View.Forward);
            if (size < 3)
                size = 3;
            long half = size >> 1;
            Colors color = kind == Hunter ? Colors.Orange : kind == Thief ? Colors.LightRed : Colors.White;
            if (!Canvas.AddBox(x - size, y - half, x + size, y + half, color))
                continue;
            screenX_[i] = x;
            screenY_[i] = y;
            size_[i] = size;

            // Wings up, level, down, level.
            uint beat = ((wing_ >> 2) + i) & 3;
            long tip = beat == 0 ? -half : beat == 2 ? half : 0;
            Canvas.Mirrored(x, 0, y, size, y + tip);
            if (size < 6)
                continue;
            long inner = size - (size >> 2), low = y + half - (tip >> 2);
            if (low > y + half)
                low = y + half;
            Canvas.Mirrored(x, size, y + tip, inner, low);
            Canvas.Mirrored(x, inner, low, 0, y);
            Canvas.Line(x, y - (half >> 1), x, y + half);
        }
    }
}
