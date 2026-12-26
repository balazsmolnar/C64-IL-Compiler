using C64Lib;

namespace Catacombs;

// The catacombs: a grid of rooms (nonzero = a room, see Info; 0 = solid
// rock), carved anew for every floor of every run. The rooms at odd
// coordinates are nodes, joined through the cells between them, so two rooms
// side by side always have a door between them. A floor is a perfect maze
// (one way between any two rooms) with a few extra doors knocked through:
// dead ends to put things in, and loops to run round.
//
// Cells are numbered y * 12 + x. The outer ring is never a room, so a step
// from any room stays inside the arrays.
static class Maze
{
    public const uint Width = 12;
    public const uint Height = 12;
    const uint Cells = 144;
    const uint Rock = 255;              // while carving: not part of this floor
    public const uint Start = 13;       // room (1, 1): the way in, and out

    // What lies in a room.
    public const uint Nothing = 0, Relic = 1, Gold = 2, Chest = 3, Mimic = 4, Potion = 5, Chicken = 6, Weapon = 7;
    public const uint Guardian = 16;    // + kind (0-3) + 4 * skill (0-3)

    static uint[] cells_, things_, stack_;
    static uint edge_;                  // the last room column and row of this floor
    static uint theme_;
    public static uint Margin;          // columns to the left of it, on the map (Minimap.cs)

    // Once, at boot.
    public static void Boot()
    {
        cells_ = new uint[Cells];
        things_ = new uint[Cells];
        stack_ = new uint[25];
    }

    // C64.Random is an 8-bit generator that starts the same every time and
    // whose neighbours look alike: stirred with the CIA's cycle counter,
    // which depends on when the player pressed fire.
    static uint Dice()
    {
        return C64.Random() ^ C64.GetMemory(0xDC04, 0);
    }

    // The cell `dir` (0-3: east, south, west, north) of `p`; the arrays'
    // index wraps, which is what makes the subtraction work.
    static uint Beside(uint p, uint dir)
    {
        if (dir == 0)
            return p + 1;
        if (dir == 1)
            return p + Width;
        if (dir == 2)
            return p - 1;
        return p - Width;
    }

    static void Carve(uint p)
    {
        // Neighbouring rooms differ in theme; the props are anybody's guess.
        uint r = Dice();
        theme_ = theme_ + 1 + (r >> 6);
        if (theme_ >= RoomArt.ThemeCount)
            theme_ = theme_ - RoomArt.ThemeCount;
        cells_[p] = ((theme_ + 1) << 5) | (r & 15);
    }

    // Floor 1 has 3x3 nodes (some 20 rooms), floor 2 4x4, the rest 5x5.
    public static void Generate(uint floor)
    {
        edge_ = floor == 1 ? 5u : floor == 2 ? 7u : 9u;
        Margin = (11 - edge_) >> 1;
        for (uint i = 0; i < Cells; i++)
        {
            uint x = i % Width;
            uint y = i / Width;
            cells_[i] = x == 0 || y == 0 || x > edge_ || y > edge_ ? Rock : 0u;
            things_[i] = Nothing;
        }

        // Depth first, a random way at a time, back up when stuck.
        uint p = Start;
        uint depth = 0;
        bool carving = true;
        theme_ = 0;
        cells_[Start] = 0x25;           // first impressions: grey stone, both torches lit, a banner
        while (carving)
        {
            uint dir = Dice() >> 6;
            uint turn = 0;
            while (turn < 4 && !Uncut(p, dir))
            {
                dir = (dir + 1) & 3;
                turn = turn + 1;
            }
            if (turn < 4)
            {
                p = Beside(p, dir);
                Carve(p);
                p = Beside(p, dir);
                Carve(p);
                depth = depth + 1;
                stack_[depth] = p;
            }
            else if (depth == 0)
            {
                carving = false;
            }
            else
            {
                depth = depth - 1;
                p = depth == 0 ? Start : stack_[depth];
            }
        }

        // The rock turns solid; then the extra doors.
        for (uint i = 0; i < Cells; i++)
        {
            if (cells_[i] == Rock)
                cells_[i] = 0;
        }
        uint loops = edge_ >> 1;
        while (loops != 0)
        {
            p = Node();
            uint door = Beside(p, loops & 1);
            uint next = Beside(door, loops & 1);
            if (next < Cells && cells_[next] != 0)
            {
                if (cells_[door] == 0)
                    Carve(door);
                loops = loops - 1;
            }
        }
        Fill(floor);
    }

    // Is the node two cells on still uncut?
    static bool Uncut(uint p, uint dir)
    {
        uint q = Beside(Beside(p, dir), dir);
        return q < Cells && cells_[q] == 0;
    }

    // Any node of the floor.
    static uint Node()
    {
        uint p = Cells;
        while (p >= Cells || (p & 1) == 0 || cells_[p] == 0 || ((p / Width) & 1) == 0)
            p = Dice();
        return p;
    }

    static uint Doors(uint p)
    {
        uint n = 0;
        for (uint dir = 0; dir < 4; dir++)
        {
            if (cells_[Beside(p, dir)] != 0)
                n = n + 1;
        }
        return n;
    }

    // Puts `thing` in an empty room, a dead end if there is one to be had.
    // Returns the room.
    static uint Put(uint thing, bool deadEnd)
    {
        uint p = Start;
        uint tries = 0;
        while (p == Start || p >= Cells || cells_[p] == 0 || things_[p] != Nothing || (deadEnd && Doors(p) != 1))
        {
            p = Dice();
            tries = tries + 1;
            if (tries == 250)
                deadEnd = false;
        }
        things_[p] = thing;
        return p;
    }

    // The three relics lie in dead ends, each with a guardian in the room
    // before it. Then the weapon, and something in most of the other rooms.
    static void Fill(uint floor)
    {
        for (uint i = 0; i < 3; i++)
        {
            uint p = Put(Relic, true);
            uint skill = floor - 1 + i;
            uint guardian = Guardian + (skill & 3);
            if (skill > 3)
                skill = 3;
            guardian = guardian + (skill << 2);
            uint before = Start;
            if (Doors(p) == 1)
            {
                for (uint dir = 0; dir < 4; dir++)
                {
                    if (cells_[Beside(p, dir)] != 0)
                        before = Beside(p, dir);
                }
            }
            if (before == Start || things_[before] != Nothing)
                Put(guardian, false);
            else
                things_[before] = guardian;
        }
        Put(floor < 3 ? Weapon : Chicken, false);

        for (uint i = 0; i < Cells; i++)
        {
            if (cells_[i] != 0 && things_[i] == Nothing && i != Start)
            {
                uint r = Dice();
                uint thing = Nothing;
                if (r < 100)
                    thing = Gold;
                else if (r < 135)
                    thing = Chest;
                else if (r < 160)
                    thing = Mimic;
                else if (r < 178)
                    thing = Potion;
                else if (r < 186)
                    thing = Chicken;
                things_[i] = thing;
            }
        }
    }

    public static bool Solid(uint cell)
    {
        return cells_[cell] == 0;
    }

    public static uint Cell(uint x, uint y)
    {
        return y * Width + x;
    }

    public static uint ThingAt(uint cell)
    {
        return things_[cell];
    }

    public static void Take(uint cell)
    {
        things_[cell] = Nothing;
    }

    // Bits 5-7: the room's palette theme + 1 (themes 0 moss, 1 ash, 2 rust,
    // 3 crypt, 4 bone, 5 slime -- see art/room_art.py); bits 0-3 an index into
    // PropSets, the room's props (DungeonView's prop bits).
    public static uint Info(uint x, uint y)
    {
        return cells_[y * Width + x];
    }

    static readonly uint[] PropSets =
    {
        DungeonView.Banner,
        DungeonView.Niche,
        DungeonView.Bones | DungeonView.Puddle,
        DungeonView.Bones | DungeonView.Banner,
        DungeonView.Puddle,
        DungeonView.Grate | DungeonView.Banner,
        DungeonView.Banner | DungeonView.Niche,
        DungeonView.Bones | DungeonView.Niche,
        DungeonView.Dark | DungeonView.Puddle,
        DungeonView.Puddle | DungeonView.Banner,
        DungeonView.DarkRight | DungeonView.Bones,
        DungeonView.Grate,
        DungeonView.Grate | DungeonView.Puddle,
        DungeonView.Bones | DungeonView.Grate,
        DungeonView.Bones | DungeonView.Banner | DungeonView.Niche,
        DungeonView.Banner | DungeonView.Niche | DungeonView.Puddle,
    };

    public static uint Props(uint x, uint y)
    {
        return PropSets[Info(x, y) & 15];
    }

    public static bool IsWall(uint x, uint y)
    {
        if (x >= Width || y >= Height)
            return true;
        return cells_[y * Width + x] == 0;
    }

    // The compass neighbours of (x, y): rooms are always seen north-up.
    public static bool NorthIsWall(uint x, uint y)
    {
        return IsWall(x, y - 1);
    }

    public static bool SouthIsWall(uint x, uint y)
    {
        return IsWall(x, y + 1);
    }

    public static bool WestIsWall(uint x, uint y)
    {
        return IsWall(x - 1, y);
    }

    public static bool EastIsWall(uint x, uint y)
    {
        return IsWall(x + 1, y);
    }
}
