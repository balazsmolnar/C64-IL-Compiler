#if SCENE_PLAY
using C64Lib;

namespace Catacombs;

// The PLAY scene build: the game played by itself, without a keypress -- to
// the nearest relic (or weapon) by the shortest way, through whatever stands
// in it, and back to the entrance; floor after floor. (In the duels
// Encounter's own scene player takes over.) Its health is topped up on every
// room of the first three floors, so that a run gets somewhere.
static class Bot
{
    public static uint Keys;
    static uint[] distance_;
    static uint goal_;                  // 0-3: the door to take (east, south, west, north); 4: something in here
    static uint planned_;               // the cell the plan was made in
    static uint relics_;

    public static void Think(uint px, uint py, uint x, uint depth, uint relics)
    {
        uint cell = Maze.Cell(px, py);
        if (cell != planned_ || relics != relics_ || (goal_ == 4 && Maze.ThingAt(cell) == Maze.Nothing))
        {
            planned_ = cell;
            relics_ = relics;
            Plan(cell, relics == GameFlow.Relics);
        }
        uint goalX = RoomProjection.Center, goalDepth = 61;
        if (goal_ == 0)
            goalX = 100;
        else if (goal_ == 1)
            goalDepth = 0;
        else if (goal_ == 2)
            goalX = 0;
        else if (goal_ == 3)
            goalDepth = 100;
        else
        {
            goalX = 22 + ((cell * 7) & 63);
            goalDepth = 30 + ((cell * 5) & 31);
        }
        uint k = 0;
        if (x < goalX)
            k = Controls.Right;
        if (x > goalX)
            k = Controls.Left;
        if (depth < goalDepth)
            k = k | Controls.Up;
        if (depth > goalDepth)
            k = k | Controls.Down;
        if (k == 0 && Keys == 0)
            k = Controls.Fire;
        Keys = k;
    }

    static uint Beside(uint p, uint dir)
    {
        return dir == 0 ? p + 1 : dir == 1 ? p + Maze.Width : dir == 2 ? p - 1 : p - Maze.Width;
    }

    static bool Wanted(uint p, bool home)
    {
        if (home)
            return p == Maze.Start;
        uint thing = Maze.ThingAt(p);
        return thing == Maze.Relic || thing == Maze.Weapon;
    }

    // Floods the maze from here until it meets something wanted, then walks
    // the numbers back to the first door.
    static void Plan(uint from, bool home)
    {
        goal_ = 4;
        if (Wanted(from, home))
            return;
        if (distance_ == null)
            distance_ = new uint[144];
        for (uint i = 0; i < 144; i++)
            distance_[i] = 0;
        distance_[from] = 1;
        uint found = 0;
        uint d = 1;
        while (found == 0 && d < 100)
        {
            for (uint p = 0; p < 144; p++)
            {
                if (distance_[p] == d)
                {
                    for (uint dir = 0; dir < 4; dir++)
                    {
                        uint q = Beside(p, dir);
                        if (!Maze.Solid(q) && distance_[q] == 0)
                        {
                            distance_[q] = d + 1;
                            if (Wanted(q, home))
                                found = q;
                        }
                    }
                }
            }
            d = d + 1;
        }
        while (distance_[found] > 1)
        {
            uint next = found;
            for (uint dir = 0; dir < 4; dir++)
            {
                uint q = Beside(found, dir);
                if (distance_[q] == distance_[found] - 1)
                {
                    next = q;
                    goal_ = dir ^ 2;    // (the way back is the opposite)
                }
            }
            found = next;
        }
    }
}
#endif
