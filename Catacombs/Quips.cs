using C64Lib;

namespace Catacombs;

// The player's remarks (Bubble: lines of at most six letters).
static class Quips
{
    static uint next_;

    static readonly string[] BoredUpper = { "ARE WE", "FEET", "PRESS", "NICE", "HELLO?", "38911", "TORCH", "SMELLS" };
    static readonly string[] BoredLower = { "LOST?", "HURT!", "STUFF!", "BONES.", "ECHO..", "BYTES?", "IS HOT", "LIKE C" };
    static readonly string[] Nothing = { "NOPE.", "WALL.", "HMM..", "KNOCK!", "EH?", "OPEN!", "RATS!", "OW." };
    static readonly string[] Fear = { "UH-OH", "GULP!", "OH NO!", "MUMMY!" };

    // Left standing about.
    public static void Bored()
    {
        next_ = (next_ + 3) & 7;
        Bubble.Say2(BoredUpper[next_], BoredLower[next_]);
    }

    // Fire, with nothing to use it on.
    public static void Pointless()
    {
        if (Bubble.Showing)
            return;
        next_ = (next_ + 1) & 7;
        Bubble.Say(Nothing[next_]);
    }

    // A guardian, of the given skill.
    public static void Afraid(uint skill)
    {
        Bubble.Say(Fear[skill]);
    }
}
