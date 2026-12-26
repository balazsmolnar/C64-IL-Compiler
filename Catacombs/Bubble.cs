using C64Lib;

namespace Catacombs;

// What the player says (a white speech bubble over his head, one or two lines
// of six letters) and what he wins (yellow figures floating up). Sprites 6
// and 7 side by side, their two frames drawn when needed. The encounter uses
// the same two sprites for its eyes: Off() before it starts.
static class Bubble
{
    const uint FrameBytes = 63;

    static uint left_;                  // video frames it still shows; 0 = off
    static uint rise_;                  // figures: how far they have floated up
    static bool floats_;
    static uint[] parts_;               // for PlaceGroup

    public static bool Showing => left_ != 0;

    public static void Init()
    {
        parts_ = new uint[8];
        parts_[2] = (uint)C64Address.FromLabel("frm_Bubble") + 1;
        parts_[4] = 24;
        parts_[6] = parts_[2] + 1;
        left_ = 0;
    }

    public static void Off()
    {
        left_ = 0;
        C64.Sprites.VisibleMask = C64.Sprites.VisibleMask & 0x3F;
    }

    static void Start(uint fill, Colors color, bool floats)
    {
        Off();
        ulong frame = C64Address.FromLabel("spt_Bubble+64");
        C64.FillMemory(frame, 0, 128);
        if (fill != 0)
        {
            // The box: rows 9 to 17, its corners off, a tail in the middle
            // pointing down at him. (Say2 adds the upper half.)
            C64.FillMemory(frame + 27UL, 0xFF, 27);
            C64.FillMemory(frame + 91UL, 0xFF, 27);
            C64.FillMemory(frame + 56UL, 0x0F, 1);
            C64.FillMemory(frame + 59UL, 0x07, 1);
            C64.FillMemory(frame + 62UL, 0x03, 1);
        }
        parts_[3] = (uint)color;
        parts_[7] = (uint)color;
        floats_ = floats;
        rise_ = 0;
        left_ = floats ? 45u : 100u;
    }

    public static void Say(string line)
    {
        Start(1, Colors.White, false);
        C64.FillMemory(C64Address.FromLabel("spt_Bubble+64+24"), 0xFF, 3);
        C64.FillMemory(C64Address.FromLabel("spt_Bubble+128+24"), 0xFF, 3);
        C64.Sprites.DrawText(C64Address.FromLabel("spt_Bubble+64+27"), line);
    }

    public static void Say2(string upper, string lower)
    {
        Say(lower);
        C64.FillMemory(C64Address.FromLabel("spt_Bubble+64"), 0xFF, 24);
        C64.FillMemory(C64Address.FromLabel("spt_Bubble+128"), 0xFF, 24);
        C64.Sprites.DrawText(C64Address.FromLabel("spt_Bubble+64+3"), upper);
    }

    // "+250" and, on a streak, "X3" under it. (points in tens)
    public static void Prize(uint points, uint streak)
    {
        Start(0, streak > 4 ? Colors.LightGreen : Colors.Yellow, true);
        C64.Sprites.DrawText(C64Address.FromLabel("spt_Bubble+64+3"), $"+{points}0");
        if (streak > 1)
            C64.Sprites.DrawText(C64Address.FromLabel("spt_Bubble+64+30"), $"  X{streak}");
    }

    // Once per video frame: over the player's head, wherever he goes.
    public static void Update()
    {
        if (left_ == 0)
            return;
        left_ = left_ - 1;
        if (left_ == 0)
        {
            Off();
            return;
        }
        if (floats_ && (left_ & 1) == 0)
            rise_ = rise_ + 1;
        C64.Sprites.PlaceGroup(6, 2, SpriteStage.X[0], SpriteStage.Y[0] - 8 - rise_, parts_, 0);
        C64.Sprites.VisibleMask = C64.Sprites.VisibleMask | 0xC0;
    }
}
