using C64Lib;

namespace Beaconfall;

// The rules. Six beacons went out. Six power cores lie on the plain: fly low
// over one to take it aboard (three at most), and past a dark beacon to light
// it with one. Light draws moths, and a beacon drunk dry goes dark again and
// drops its core. All six burning at once end the night -- until the next.
static class Game
{
    public static ulong Score;          // in tens
    public static ulong Best = 500;
    public static uint Night;
    public static uint Shield;          // 0..FullShield
    public static uint Cargo;           // cores aboard
    public static uint Burning;         // beacons lit
    public static bool Over;

    public const uint FullShield = 64;
    public const uint Hold = 3;

    static uint nextMoth_;              // quarter seconds until one hatches
    static uint hatched_;
    static uint quarter_;               // ticks of the quarter second begun
    static uint gateWait_;              // quarter seconds until an arch works again
    static uint storm_;                 // quarter seconds to the next lightning
    static bool outside_;
    static bool odd_;

    public static void Start()
    {
        Score = 0;
        Night = 0;
        Shield = FullShield;
        Over = false;
        NextNight();
    }

    public static void NextNight()
    {
        Night++;
        Cargo = 0;
        Burning = 0;
        nextMoth_ = 80;
        hatched_ = 0;
        gateWait_ = 0;
        storm_ = 30;
        outside_ = false;
        Structures.Reset();
        Structures.Scatter(Night > 1);
        Moths.Reset(Night);
        Blasts.Reset();
        Gun.Reset();
        Flight.Init();
        Sky.Stage = 0;
    }

    static bool Near(uint o, long reach)
    {
        long dx = Structures.OffX[o] - Flight.X;
        if (dx > reach || dx < -reach)
            return false;
        long dz = Structures.OffZ[o] - Flight.Z;
        return dz < reach && dz > -reach;
    }

    public static void Step(uint ticks)
    {
        // In turn: neither can be flown past within two frames.
        odd_ = !odd_;
        if (odd_)
            TakeCores();
        else
            VisitBeacons();
        quarter_ += ticks;
        if (quarter_ < 12)
            return;
        quarter_ -= 12;
        Quarter();
    }

    static void TakeCores()
    {
        if (Flight.Height > 110)
            return;
        for (uint o = Structures.FirstCore; o < Structures.FirstCore + Structures.Cores; o++)
        {
            if (!Structures.Present[o] || !Near(o, 80))
                continue;
            if (Cargo == Hold)
            {
                Radio.Say("Three is all she can carry, Ilse.");
                return;
            }
            Structures.Present[o] = false;
            Cargo++;
            Score += 5;
            Audio.Play(AudioIds.FxPickup);
            Radio.Core(Cargo);
            return;
        }
    }

    static void VisitBeacons()
    {
        for (uint b = 0; b < Structures.Beacons; b++)
        {
            if (!Near(b, 170))
                continue;
            if (!Structures.Lit[b] && Cargo != 0)
            {
                Cargo--;
                Burning++;
                Structures.Lit[b] = true;
                Score += 25;
                Sky.Stage = Burning;
                Sky.Lightning();
                Audio.Play(AudioIds.FxBeacon);
                Audio.Layer(Burning);
                Radio.Lit(b);
            }
            // The mast itself is not to be flown into.
            if (Flight.Height < 170 && Near(b, 16))
            {
                Flight.Turn(Flight.Heading + 32768);
                Damage(8);
                Radio.Say("That beacon was there first.");
            }
            return;
        }
    }

    // What happens four times a second.
    static void Quarter()
    {
        // A burning beacon mends the shield.
        for (uint b = 0; b < Structures.Beacons; b++)
            if (Structures.Lit[b] && Shield < FullShield && Near(b, 500))
                Shield++;

        if (gateWait_ != 0)
            gateWait_--;
        else
            for (uint a = Structures.FirstArch; a < Structures.FirstArch + Structures.Arches; a++)
                if (Flight.Height < 90 && Near(a, 48))
                {
                    gateWait_ = 12;
                    Flight.Boost = 220;
                    Score += 25;
                    Audio.Play(AudioIds.FxBoost);
                    Radio.Say("WHOOSH! The ancients had places to be.");
                }

        if (Structures.Present[Structures.Teapot] && Near(Structures.Teapot, 90))
        {
            Structures.Present[Structures.Teapot] = false;
            Score += 500;
            Shield = FullShield;
            Audio.Play(AudioIds.FxBeacon);
            Radio.Say("MY TEAPOT! I looked everywhere! +5000");
        }

        // The storm all round the plain.
        const long Edge = 4600;
        bool outside = Flight.X > Edge || Flight.X < -Edge || Flight.Z > Edge || Flight.Z < -Edge;
        if (outside && !outside_)
            Radio.Say("That's the storm, Ilse. Turn round!");
        outside_ = outside;
        if (--storm_ == 0)
        {
            storm_ = outside ? 3 : 30 + (C64.Random() & 63);
            Sky.Lightning();
            if (outside)
                Damage(3);
            else
                Audio.Play(AudioIds.FxThunder);
        }
        if (outside && storm_ > 3)
            storm_ = 3;

        if (--nextMoth_ == 0)
        {
            nextMoth_ = Night > 6 ? 22 : 54 - Night * 5;
            uint most = Night > 2 ? 4 : Night + 1;
            if (Moths.Count() < most)
            {
                hatched_++;
                Moths.Hatch((hatched_ & 7) == 0 ? Moths.Queen : hatched_ % 3 == 0 ? Moths.Hunter : Moths.Thief);
            }
        }
        Radio.Tip();
    }

    // Drunk dry: the beacon's core drops out at its foot.
    public static void GoOut(uint b)
    {
        Structures.Lit[b] = false;
        Burning--;
        Sky.Stage = Burning;
        Audio.Layer(Burning);
        Audio.Play(AudioIds.FxDark);
        for (uint o = Structures.FirstCore; o < Structures.FirstCore + Structures.Cores; o++)
            if (!Structures.Present[o])
            {
                Structures.OffX[o] = Structures.OffX[b] + 60;
                Structures.OffZ[o] = Structures.OffZ[b] - 220;
                Structures.Present[o] = true;
                break;
            }
        Radio.Say("We lost a light. Its core dropped at the foot.");
    }

    public static void Damage(uint amount)
    {
        Sky.Blow();
        Flight.Shake = 6;
        Audio.Play(AudioIds.FxCrash);
        if (Shield <= amount)
        {
            Shield = 0;
            Over = true;
            return;
        }
        Shield -= amount;
    }
}
