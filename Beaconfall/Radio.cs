using C64Lib;

namespace Beaconfall;

// Odd, at the colony's one radio: a line of text above the instruments,
// typed out as it comes in.
static class Radio
{
    const uint Row = 21;
    const uint Lasts = 220;             // ticks a message stays

    static uint typed_;                 // columns shown so far, 40 = all
    static uint left_;                  // ticks
    static uint tip_, wait_;
    static uint quip_;

    public static void Reset()
    {
        tip_ = 0;
        wait_ = 4;
        left_ = 0;
        typed_ = 40;
        Blank();
    }

    static void Blank()
    {
        Panel.Begin();
        C64.Screen.ClearCells(0, Row, 40, 1);
        Panel.End();
    }

    // Drawn black on black at once, then uncovered bit by bit.
    public static void Say(string text)
    {
        Panel.Begin();
        C64.Screen.ClearCells(0, Row, 40, 1);
        C64.Screen.PaintCells(0, Row, 40, 1, 0);
        C64.Screen.DrawFontText(0, Row, text, C64Address.FromLabel("font_Body"), 0);
        Panel.End();
        typed_ = 0;
        left_ = Lasts;
    }

    public static void Step(uint ticks)
    {
        if (typed_ != 40)
        {
            Panel.Begin();
            C64.Screen.PaintCells(typed_, Row, 2, 1, 0xD0);
            Panel.End();
            typed_ += 2;
        }
        else if (left_ > ticks)
            left_ -= ticks;
        else if (left_ != 0)
        {
            left_ = 0;
            Blank();
        }
    }

    // How to play, on the first night, one line at a time while nothing else
    // is said. Four times a second.
    public static void Tip()
    {
        if (tip_ == 6 || left_ != 0 || Game.Night != 1 || --wait_ != 0)
            return;
        wait_ = 8;
        Say(Tips[tip_]);
        tip_++;
    }

    static readonly string[] Tips =
    {
        "Odd here. Six beacons out. Night is falling.",
        "The Tallow spilled her cores. Green dots, ahead right.",
        "Skim low over a core to grab it.",
        "Then fly it past a dark beacon. Any one will do.",
        "Moths love light. Moths do not love your gun.",
        "Arches make you fast. Nobody knows why. Enjoy.",
    };
    static readonly string[] Cores =
    {
        "Core aboard. Mind the upholstery.",
        "Two cores. It is getting warm in there?",
        "Hold full. Go and light something!",
    };
    static readonly string[] Beacons =
    {
        "Beacon One burns! I can see my socks again.",
        "Beacon Two is up. The goats are cheering.",
        "Beacon Three! Somebody hug a technician.",
        "Beacon Four. That one always sulks.",
        "Beacon Five lit. The soup is thawing.",
        "Beacon Six! Nobody ever goes there. Thank you.",
    };
    static readonly string[] Quips =
    {
        "Moth down. Fluff everywhere.",
        "Good shot. It was just a jumper-eater.",
        "One less for the wardrobe.",
        "Splat! That is the technical term.",
    };

    public static void Core(uint cargo) => Say(Cores[cargo - 1]);

    public static void Lit(uint beacon)
    {
        if (Game.Burning == 5)
            Say("FIVE! One more, Ilse. One more!");
        else if (Game.Burning != 6)
            Say(Beacons[beacon]);
    }

    public static void Kill(uint kind, uint chain)
    {
        if (kind == Moths.Queen)
            Say("You got the QUEEN! She owed me money.");
        else if (chain == 5)
            Say("FIVE IN A ROW! Save some for the museum.");
        else if (chain == 3)
            Say("Three in a row! Who taught you that? Me.");
        else if (chain == 1)
        {
            quip_ = (quip_ + 1) & 3;
            Say(Quips[quip_]);
        }
    }
}
