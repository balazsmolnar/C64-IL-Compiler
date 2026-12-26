using C64Lib;

namespace Catacombs;

// What moves in every room without guarding anything:
//   the Crawler (SpriteStage actor 2): a spider that scuttles across the
//     floor in bursts and freezes in between -- and can be trodden on;
//   the Flyer (actor 3): a bat circling up by the far wall. It only appears
//     in rooms with nothing in them, which need its sprite;
//   the Reaper, who takes the Crawler's place once he is awake: he drifts
//     through the walls after the player, room after room, until the player
//     is out of this floor.
static class Vermin
{
    const uint FloorY = 152;                // the crawler's first line on the floor
    const ulong Left = 44, Right = 276;
    const uint SplatTime = 40, ReaperPause = 35;

    static ulong crawlerX_, flyerX_;
    static bool crawlerRight_, flyerRight_;
    static uint run_;                       // frames left of this burst (or of this pause)
    static bool running_;
    static uint tick_;
    static uint splat_;                     // frames left that it lies there, flat
    static uint speed_;
    static uint away_;                      // turns (2 frames each) until the Reaper steps out of the wall
    public static bool Awake;               // the Reaper is

    static readonly uint[] Swoop = { 44, 46, 49, 53, 58, 62, 65, 67, 68, 67, 65, 62, 58, 53, 49, 46 };
    static readonly uint[] Flap = { 0, 1, 2, 1 };

    public static void Init()
    {
        crawlerX_ = 90;
        flyerX_ = 200;
        SpriteStage.Part(SpriteStage.Crawler, (uint)Colors.Black, 12, 31);
        SpriteStage.Part(SpriteStage.Flyer, SpriteStage.Multi | (uint)Colors.LightRed, 12, 42);
        SpriteStage.Count[2] = 1;
        SpriteStage.Count[3] = 1;
        SpriteStage.Y[2] = FloorY;
        splat_ = 0;
        Awake = false;
    }

    // The Reaper wakes. The deeper, the faster.
    public static void Wake(uint floor)
    {
        Awake = true;
        speed_ = floor < 3 ? 2u : 3u;
        SpriteStage.Parts[SpriteStage.Crawler + SpriteStage.Color] = SpriteStage.Multi | (uint)Colors.LightGreen;
        Vanish();
    }

    // Another room, or he has just struck: he has to come through the wall
    // again first.
    public static void Vanish()
    {
        if (Awake)
        {
            away_ = ReaperPause;
            SpriteStage.Y[2] = 0;
        }
    }

    // Is the player on it? (Wrapping arithmetic, as in SpriteStage.PlayerAtFeature.)
    static bool Touched(uint rx, uint ry)
    {
        return (uint)SpriteStage.X[0] - (uint)SpriteStage.X[2] + rx < rx + rx && SpriteStage.Y[0] - SpriteStage.Y[2] + ry < ry + ry;
    }

    // The player has just trodden on the spider.
    public static bool Squashed()
    {
        if (Awake || splat_ != 0 || !Touched(9, 5))
            return false;
        splat_ = SplatTime;
        SpriteStage.Parts[SpriteStage.Crawler + SpriteStage.Color] = (uint)Colors.LightGreen;
        SpriteStage.Parts[SpriteStage.Crawler + SpriteStage.Frame] = SpriteStage.Things + Frame.Splat;
        return true;
    }

    // The Reaper has the player.
    public static bool Caught()
    {
        return Awake && away_ == 0 && Touched(11, 8);
    }

    // Once per video frame. The bat and the thing on the floor take turns, a
    // video frame each (see SpriteStage.Tick), so each moves every other frame.
    public static void Animate()
    {
        tick_ = tick_ + 1;
        if ((SpriteStage.Tick & 1) == 0)
            Fly();
        else if (Awake)
            Hunt();
        else
            Crawl();
    }

    static void Hunt()
    {
        if (away_ != 0)
        {
            away_ = away_ - 1;
            if (away_ == 0)
            {
                // (out of the far corner, never on top of the player)
                SpriteStage.X[2] = SpriteStage.X[0] < 160 ? 248UL : 72UL;
                SpriteStage.Y[2] = 126;
            }
            return;
        }
        ulong x = SpriteStage.X[2];
        ulong goal = SpriteStage.X[0];
        if (x + 2 < goal)
            x = x + speed_;
        else if (x > goal + 2)
            x = x - speed_;
        SpriteStage.X[2] = x;
        uint y = SpriteStage.Y[2];
        if (y < SpriteStage.Y[0])
            y = y + 1;
        else if (y > SpriteStage.Y[0])
            y = y - 1;
        SpriteStage.Y[2] = y;
        // The rags wave, and he bobs as he comes.
        SpriteStage.Parts[SpriteStage.Crawler + SpriteStage.Frame] = SpriteStage.Things + Frame.Reaper + ((tick_ >> 3) & 1);
        SpriteStage.Parts[SpriteStage.Crawler + SpriteStage.Dy] = 28 + ((tick_ >> 4) & 1);
    }

    static void Crawl()
    {
        if (splat_ != 0)
        {
            splat_ = splat_ - 1;
            if (splat_ == 0)
            {
                // Its cousin comes in by the wall.
                crawlerX_ = Left;
                SpriteStage.Parts[SpriteStage.Crawler + SpriteStage.Color] = (uint)Colors.Black;
            }
            else
                return;
        }
        if (run_ == 0)
        {
            uint r = C64.Random();
            run_ = 10 + (r & 31);
            running_ = !running_;
            if (r > 127)
                crawlerRight_ = !crawlerRight_;
            if (running_)
                SpriteStage.Y[2] = 130 + (r & 31);     // a new line across the floor each dash
        }
        run_ = run_ - 1;

        uint pose = 2;                      // at rest, legs spread
        if (running_)
        {
            if (crawlerRight_)
            {
                crawlerX_ = crawlerX_ + 4;
                if (crawlerX_ > Right)
                    crawlerRight_ = false;
            }
            else
            {
                crawlerX_ = crawlerX_ - 4;
                if (crawlerX_ < Left)
                    crawlerRight_ = true;
            }
            pose = (tick_ >> 1) & 1;
        }
        SpriteStage.X[2] = crawlerX_;
        SpriteStage.Parts[SpriteStage.Crawler + SpriteStage.Frame] = SpriteStage.Hi + Frame.Crawler + pose;
    }

    static void Fly()
    {
        if (SpriteStage.Y[1] == 0)
        {
            if (flyerRight_)
            {
                flyerX_ = flyerX_ + 2;
                if (flyerX_ > Right)
                    flyerRight_ = false;
            }
            else
            {
                flyerX_ = flyerX_ - 2;
                if (flyerX_ < Left)
                    flyerRight_ = true;
            }
            SpriteStage.X[3] = flyerX_;
            SpriteStage.Y[3] = Swoop[(tick_ >> 2) & 15];
            SpriteStage.Parts[SpriteStage.Flyer + SpriteStage.Frame] = SpriteStage.Mc + Frame.Flyer + Flap[(tick_ >> 2) & 3];
        }
    }
}
