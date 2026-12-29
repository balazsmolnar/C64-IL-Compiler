using C64Lib;

[assembly: RawImage(Resource = "panel.img", Label = "Panel")]
[assembly: RawAssembly(Order = 20, Resource = "font.asm")]

namespace Beaconfall;

// The instruments, rows 22-24. The panel is always shown from buffer 0
// (sky.asm), so everything here is drawn once, when it changes.
//
// The scope shows the plain around the craft, heading up: beacons as bars
// (solid when lit), cores as dots, moths as a pair of blinking ones. Three of
// its sixteen blips move a frame, so it trails a little in a hard turn, as
// such things did.
static class Panel
{
    const uint Black = 0x00;
    const uint Dim = 0xB0, Green = 0xD0, Yellow = 0x70, Red = 0xA0, White = 0x10;

    // What is shown now, to change only what differs.
    static ulong score_, best_;
    static uint shield_, cargo_, night_;
    static uint[] lamp_ = new uint[Structures.Beacons];

    // Drawing goes to buffer 0 between these two.
    public static void Begin() => C64.Screen.SetDrawBuffer(0);
    public static void End() => C64.Screen.SetDrawBuffer(Canvas.Buffer);

    public static void Init()
    {
        C64.Screen.DrawImage(0, 21, C64Address.FromLabel("img_Panel"));
        score_ = best_ = 0xFFFF;
        shield_ = cargo_ = night_ = 255;
        for (uint b = 0; b < Structures.Beacons; b++)
            lamp_[b] = 255;
        for (uint i = 0; i < Blips; i++)
            blipShape_[i] = 0;
        Step();
    }

    static void Number(uint column, uint row, uint width, ulong value, uint color)
    {
        C64.Screen.ClearCells(column, row, width, 1);
        ulong x = C64.Screen.DrawFontText((ulong)column << 3, row, value.ToString(), C64Address.FromLabel("font_BodyMono"), color);
        if (width > 2)
            C64.Screen.DrawFontText(x, row, "0", C64Address.FromLabel("font_BodyMono"), color);
    }

    public static void Step()
    {
        Begin();
        if (score_ != Game.Score)
        {
            score_ = Game.Score;
            Number(5, 22, 7, score_, White);
        }
        if (best_ != Game.Best)
        {
            best_ = Game.Best;
            Number(33, 24, 7, best_, Yellow);
        }
        if (night_ != Game.Night)
        {
            night_ = Game.Night;
            Number(33, 22, 2, night_, White);
        }
        uint shield = (Game.Shield + 7) >> 3;
        if (shield_ != shield)
        {
            shield_ = shield;
            C64.Screen.PaintCells(5, 23, 8, 1, Black);
            C64.Screen.PaintCells(5, 23, shield, 1, shield > 5 ? Green : shield > 2 ? Yellow : Red);
        }
        if (cargo_ != Game.Cargo)
        {
            cargo_ = Game.Cargo;
            C64.Screen.PaintCells(5, 24, 6, 1, Dim);
            C64.Screen.PaintCells(5, 24, cargo_ + cargo_, 1, Green);
        }
        for (uint b = 0; b < Structures.Beacons; b++)
        {
            uint lamp = !Structures.Lit[b] ? Dim : Structures.Bitten[b] && (blink_ & 2) != 0 ? Red : Yellow;
            if (lamp_[b] == lamp)
                continue;
            lamp_[b] = lamp;
            C64.Screen.PaintCells(34 + b, 23, 1, 1, lamp);
        }
        blink_++;
        Scope();
        End();
    }

    // The blips: 0-5 beacons, 6-11 cores, 12-15 moths.
    const uint Blips = 12 + Moths.Max;
    const uint FirstMoth = 12;
    static uint[] blipX_ = new uint[Blips];     // from the scope's left edge
    static uint[] blipY_ = new uint[Blips];
    static uint[] blipShape_ = new uint[Blips]; // 0 none, 1 a dot, 2 a bar, 3 a block
    static uint nextThing_, nextMoth_, blink_;

    // How far out a blip can be, by its distance above or below the middle.
    static readonly int[] Reach = { 45, 45, 44, 43, 42, 40, 38, 35, 31, 25 };

    static void Scope()
    {
        Blip(nextThing_);
        Blip(nextThing_ + 6);
        if (++nextThing_ == 6)
            nextThing_ = 0;
        Blip(FirstMoth + nextMoth_);
        nextMoth_ = (nextMoth_ + 1) & (Moths.Max - 1);
        // The craft.
        C64.Screen.DrawLine(158, 188, 161, 188);
        C64.Screen.SetPixel(159, 187);
        C64.Screen.SetPixel(160, 187);
    }

    static void Blip(uint i)
    {
        if (blipShape_[i] != 0)
            Plot(i, false);
        long x, z;
        uint shape;
        if (i < FirstMoth)
        {
            shape = i >= Structures.Beacons ? 1u : Structures.Lit[i] ? 3u : 2u;
            if (!Structures.Present[i])
                shape = 0;
            x = Structures.OffX[i];
            z = Structures.OffZ[i];
        }
        else
        {
            uint m = i - FirstMoth;
            shape = Moths.Kind[m] == Moths.None || (blink_ & 4) != 0 ? 0u : 2u;
            x = Moths.X[m];
            z = Moths.Z[m];
        }
        blipShape_[i] = shape;
        if (shape == 0)
            return;
        x -= Flight.X;
        z -= Flight.Z;
        // 85 units a pixel across, 340 down.
        View.Turn((x >> 6) - (x >> 8), (z >> 6) - (z >> 8));
        int across = (int)View.Right, down = (int)(-View.Forward >> 2);
        if (down > 9)
            down = 9;
        else if (down < -9)
            down = -9;
        int reach = Reach[down < 0 ? -down : down];
        if (across > reach)
            across = reach;
        else if (across < -reach)
            across = -reach;
        blipX_[i] = (uint)(across + 47);
        blipY_[i] = (uint)(down + 188);
        Plot(i, true);
    }

    static void Plot(uint i, bool on)
    {
        ulong x = 112 + (ulong)blipX_[i];
        uint y = blipY_[i], shape = blipShape_[i];
        C64.Screen.SetPixel(x, y, on);
        if (shape == 1)
            return;
        C64.Screen.SetPixel(x + 1, y, on);
        if (shape == 2)
            return;
        C64.Screen.SetPixel(x, y + 1, on);
        C64.Screen.SetPixel(x + 1, y + 1, on);
    }
}
