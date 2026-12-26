using C64Lib;

namespace Catacombs;

// What the room on screen holds (SpriteStage actor 1; Maze.ThingAt says what
// it is): its guardian, or something lying on the floor -- a relic, gold, a
// weapon, something to drink or eat, a chest, or a thing that looks like one.
static class Feature
{
    // Besides the Maze's things: a chest already opened, a mimic that has bitten.
    const uint OpenChest = 8, FedMimic = 9;

    const uint Front = SpriteStage.Feature, Back = SpriteStage.Feature + 4;     // its two sprites
    const uint GiantSpider = 3;                     // two sprites side by side, not stacked
    const uint PatrolFar = 128, PatrolNear = 152;   // a guardian's way: floor y
    static readonly uint[] KindColor = { 0x8F, 0x85, 0x8B, 0x84 };  // light grey, green, dark grey, violet (+ multicolour)

    // By thing (Relic .. Weapon): frame in the Things sheet and colour. Gold
    // and weapons are in the Chars sheet (Place).
    static readonly uint[] Frames = { 0, 0, 0, Frame.Chest, Frame.Chest, Frame.Potion, Frame.Chicken, 0 };
    static readonly uint[] ThingColor = { 0, 0x87, 0x87, 0x87, 0x87, 0x8A, 0x8F, 0x8F };

    // The glint on a prize runs along it in four steps, then rests.
    static readonly uint[] GlintDx = { 4, 7, 10, 13 };
    static readonly uint[] GlintDy = { 37, 36, 35, 34 };
    static readonly uint[] GlintColor = { (uint)Colors.Grey3, (uint)Colors.White, (uint)Colors.Yellow, (uint)Colors.White };

    public static uint Thing;           // Maze.Nothing: the room is empty
    static uint kind_;                  // a guardian's
    static uint tick_;
    static uint guardY_;
    static bool guardNear_;

    public static bool IsGuardian => Thing >= Maze.Guardian;

    // The room `cell` is entered and holds `thing`. `blade`: the next weapon
    // to be found is 0 the sword, 1 the axe.
    public static void Place(uint thing, uint cell, uint blade)
    {
        Thing = thing;
        SpriteStage.Y[1] = 0;
        if (thing == Maze.Nothing)
            return;
        SpriteStage.Count[1] = 2;
        SpriteStage.Y[3] = 0;           // the bat: its sprite is needed here
        if (thing >= Maze.Guardian)
        {
            // Two sprites stacked, the top above the legs; the spider's two
            // halves side by side.
            kind_ = thing & 3;
            uint dx = 12, dx2 = 12;
            if (kind_ == GiantSpider)
            {
                dx = 0;
                dx2 = 24;
            }
            SpriteStage.Part(Front, KindColor[kind_], dx, 12);
            SpriteStage.Part(Back, KindColor[kind_], dx2, 33);
            SpriteStage.X[1] = 160;
            guardY_ = 140;
            SpriteStage.Y[1] = guardY_;
            Pace();
            return;
        }

        uint frame = SpriteStage.Things + Frames[thing];
        uint color = ThingColor[thing];
        if (thing == Maze.Relic)
        {
            uint which = cell % 3;      // chalice, crown, idol
            frame = SpriteStage.Things + which;
            if (which == 2)
                color = SpriteStage.Multi | (uint)Colors.LightGreen;
        }
        if (thing == Maze.Gold)
            frame = SpriteStage.Mc + Frame.Treasure;
        if (thing == Maze.Weapon)
            frame = SpriteStage.Mc + Frame.Sword + blade;
        SpriteStage.Part(Front, (uint)Colors.White, 12, 0);
        SpriteStage.Parts[Front + SpriteStage.Frame] = SpriteStage.Hi + Frame.Spark;
        SpriteStage.Part(Back, color, 12, 33);
        SpriteStage.Parts[Back + SpriteStage.Frame] = frame;
        // Somewhere on the floor, out of the way of whoever comes in.
        uint depth = 30 + ((cell * 5) & 31);
        SpriteStage.X[1] = RoomProjection.ScreenX(22 + ((cell * 7) & 63), depth);
        SpriteStage.Y[1] = (uint)RoomProjection.ScreenY(depth);
    }

    // Off the stage: taken, or slain.
    public static void Clear()
    {
        Thing = Maze.Nothing;
        SpriteStage.Y[1] = 0;
    }

    // The lid flies up: a chest's, or a mimic's.
    public static void Open()
    {
        bool mimic = Thing == Maze.Mimic;
        Thing = mimic ? FedMimic : OpenChest;
        Lid(mimic ? Frame.MimicOpen : Frame.ChestOpen);
        SpriteStage.Parts[Front + SpriteStage.Dy] = 0 - SpriteStage.Y[1];
    }

    static void Lid(uint frame)
    {
        SpriteStage.Parts[Back + SpriteStage.Frame] = SpriteStage.Things + frame;
        SpriteStage.Parts[Back + SpriteStage.Color] = frame == Frame.MimicOpen
            ? SpriteStage.Multi | (uint)Colors.White : SpriteStage.Multi | (uint)Colors.Yellow;
    }

    // Once per video frame.
    public static void Animate()
    {
        tick_ = tick_ + 1;
        // Every other video frame only (see SpriteStage.Tick).
        if (Thing == Maze.Nothing || (SpriteStage.Tick & 1) != 0)
            return;
        if (Thing >= Maze.Guardian)
        {
            Pace();
            return;
        }
        if (Thing == FedMimic)
        {
            // Chewing, very pleased with itself.
            Lid((tick_ & 8) == 0 ? Frame.MimicOpen : Frame.Chest);
            return;
        }
        if (Thing == Maze.Mimic || Thing == Maze.Chest)
        {
            // A chest is only a chest. But every few seconds a mimic can't
            // help licking its teeth...
            if (Thing == Maze.Mimic)
                Lid((tick_ & 0x7C) == 0x40 ? Frame.MimicOpen : Frame.Chest);
            SpriteStage.Parts[Front + SpriteStage.Dy] = 0 - SpriteStage.Y[1];
            return;
        }
        if (Thing != OpenChest)
            Twinkle();
    }

    // A glint travelling along the prize every second or so; hidden in
    // between (sprite Y 0 is above the screen).
    static void Twinkle()
    {
        uint step = (tick_ >> 2) & 15;
        uint dy = 0 - SpriteStage.Y[1];
        if (step < 4)
        {
            SpriteStage.Parts[Front] = GlintDx[step];
            SpriteStage.Parts[Front + SpriteStage.Color] = GlintColor[step];
            dy = GlintDy[step];
        }
        SpriteStage.Parts[Front + SpriteStage.Dy] = dy;
    }

    // The guardian paces towards us and back: a pixel every fourth frame, a
    // step every 8, the body dipping as each foot lands.
    static void Pace()
    {
        if ((tick_ & 2) == 0)
        {
            if (guardNear_)
            {
                guardY_ = guardY_ + 1;
                if (guardY_ > PatrolNear)
                    guardNear_ = false;
            }
            else
            {
                guardY_ = guardY_ - 1;
                if (guardY_ < PatrolFar)
                    guardNear_ = true;
            }
            SpriteStage.Y[1] = guardY_;
        }
        // Stacked: the top stays, the legs step, the body dips. The spider:
        // left and right halves, the legs alternating in pairs.
        uint step = (tick_ >> 3) & 1;
        uint first = SpriteStage.Mc + Frame.Guardian + kind_ * 3;
        uint front = first;
        uint dy = 12 + step;
        if (kind_ == GiantSpider)
        {
            front = first + step;
            first = first + 1;
            dy = 33;
        }
        SpriteStage.Parts[Front + SpriteStage.Frame] = front;
        SpriteStage.Parts[Front + SpriteStage.Dy] = dy;
        SpriteStage.Parts[Back + SpriteStage.Frame] = first + 1 + step;
    }
}
