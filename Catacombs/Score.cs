using C64Lib;

namespace Catacombs;

// The score and what makes it grow: everything worth points goes through
// Add, multiplied by the GREED STREAK -- one more for every prize in a row,
// up to nine, and back to one the moment the player is hurt. The best score
// stays until the machine is switched off.
//
// Five decimal digits, most significant first; the panel's sixth is always 0
// (so points here are in tens).
static class Score
{
    const uint Digits = 5;
    const uint MaxStreak = 9;

    static uint[] now_, best_;
    public static uint Streak;
    public static bool Record;          // this run beat the best score

    // Once, at boot.
    public static void Boot()
    {
        now_ = new uint[Digits];
        best_ = new uint[Digits];
    }

    // A new run.
    public static void Init()
    {
        for (uint i = 0; i < Digits; i++)
            now_[i] = 0;
        Streak = 1;
        Record = false;
    }

    // `points` tens of points, times the streak: shown over the player's head
    // and on the panel. The streak then grows.
    public static void Prize(uint points)
    {
        Bubble.Prize(points, Streak);
        for (uint i = 0; i < Streak; i++)
            Add(points);
        if (Streak < MaxStreak)
            Streak = Streak + 1;
        Draw();
    }

    // Plain points: no streak, no show.
    public static void Add(uint points)
    {
        uint i = Digits;
        while (i != 0 && points != 0)
        {
            i = i - 1;
            uint d = now_[i] + points % 10;
            points = points / 10;
            if (d > 9)
            {
                d = d - 10;
                points = points + 1;
            }
            now_[i] = d;
        }
    }

    public static void Draw()
    {
        for (uint i = 0; i < Digits; i++)
            Hud.Digit(21 + i, now_[i]);
    }

    // The end of a run: the best score is brought up to date.
    public static void Close()
    {
        uint i = 0;
        while (i < Digits - 1 && now_[i] == best_[i])
            i = i + 1;
        if (now_[i] > best_[i])
        {
            Record = true;
            for (i = 0; i < Digits; i++)
                best_[i] = now_[i];
        }
    }

    // The rank the score earns: 0-5.
    public static uint Rank()
    {
        if (now_[0] != 0)
            return 5;
        uint k = now_[1];               // thousands of tens: 10,000 points each
        if (k > 4)
            return 4;
        if (k > 1)
            return 3;
        if (k == 1)
            return 2;
        return now_[2] > 2 ? 1u : 0u;
    }

    // Hi-res text (the screens around the game).
    public static void Write(uint column, uint row, bool best, uint matrix)
    {
        uint[] digits = best ? best_ : now_;
        for (uint i = 0; i < Digits; i++)
        {
            uint digit = digits[i];
            C64.Screen.DrawText(column + i, row, digit.ToString(), matrix);
        }
        C64.Screen.DrawText(column + Digits, row, "0", matrix);
    }
}
