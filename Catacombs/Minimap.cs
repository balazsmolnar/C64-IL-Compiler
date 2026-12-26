using C64Lib;

namespace Catacombs;

// The panel's map (see Hud.cs): the floor's rooms (up to 9x9, in the middle) in the window of
// panel columns 32-37, one room = 2x2 multicolour pixels, from line 8 of the
// panel. Only rooms the player has been in are drawn (fog of war), in grey;
// the room the player is in is the "you are here" mark, which blinks
// yellow / red (never off, never like the rooms around it).
//
// The window's 6x3 cells live in RAM (hud_Map, HudArt.cs) as tiles. A room
// is half a bitmap byte on two lines: revealing, marking or blinking one
// changes two bytes there and copies that one cell to the screen. In a
// room's four bits per line, %1010 is explored (grey), %1111 the mark
// (yellow) and %0101 its blink (red): a blink is an exclusive-or with %1010.
static class Minimap
{
    static uint index_;             // the current room's first byte in hud_Map
    static uint mask_, blink_;      // its half of that byte; the bits a blink flips
    static uint column_, row_;      // the screen cell holding it
    static bool atStart_;           // it is the way out

    public static void Init()
    {
        C64.FillMemory(C64Address.FromLabel("hud_Map"), 0, 144);
        C64.CopyMemory(C64Address.FromLabel("hud_Map+100"), C64Address.FromLabel("hud_MapSill"), 44); // the window's sill
        mask_ = 0;
#if SCENE_TIMING || SCENE_TIMINGM
        C64.Screen.SetSplit(21, ScreenMode.Bitmap); // the timing readout is hi-res text
#endif
    }

    public static void Enter(uint x, uint y)
    {
        bool atStart = x == 1 && y == 1;
        x = x + Maze.Margin;
        y = y + Maze.Margin - 1;
        if (mask_ != 0)
        {
            // the room left behind: explored -- or, for the way out, red
            uint seen = blink_ ^ mask_;
            if (atStart_)
                seen = blink_;
            Store((C64.GetMemory(C64Address.FromLabel("hud_Map"), index_) | mask_) ^ seen);
        }
        atStart_ = atStart;
        index_ = C64.GetMemory(C64Address.FromLabel("hud_MapRow-1"), y) + (x & 0xFE) * 4;
        row_ = C64.GetMemory(C64Address.FromLabel("hud_MapCellRow-1"), y);
        column_ = 32 + (x >> 1);
        mask_ = 0xF0;
        blink_ = 0xA0;
        if ((x & 1) != 0)
        {
            mask_ = 0x0F;
            blink_ = 0x0A;
        }
        Store(C64.GetMemory(C64Address.FromLabel("hud_Map"), index_) | mask_);                       // this one: bright
    }

    // The mark's blink.
    public static void Flip()
    {
        Store(C64.GetMemory(C64Address.FromLabel("hud_Map"), index_) ^ blink_);
    }

    static void Store(uint value)
    {
        C64.FillMemory(C64Address.FromLabel("hud_Map") + index_, value, 2);
        C64.Screen.DrawTiles(column_, row_, 1, 1, C64Address.FromLabel("hud_Map"), index_ >> 3);
    }
}
