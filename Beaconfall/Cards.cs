using C64Lib;

[assembly: RawImage(Resource = "logo.img", Label = "Logo")]

namespace Beaconfall;

// Everything between the flights: the title, the story, the reckoning after a
// night and at the end.
static class Cards
{
    static bool held_;

    // Fire, once a press.
    public static bool Fired()
    {
        bool fire = (C64.Joysticks.Joystick2.Pressed & JoystickButtons.Fire) != 0;
        bool pressed = fire && !held_;
        held_ = fire;
        return pressed;
    }

    // Waits for fire, or so many quarter seconds.
    static void Wait(uint quarters)
    {
        uint ticks = 0;
        while (quarters != 0 && !Fired())
        {
            C64.Screen.WaitForVBlank();
            Radio.Step(1);
            if (++ticks == 12)
            {
                ticks = 0;
                quarters--;
            }
        }
    }

    static void Line(uint row, string text, uint color)
    {
        ulong font = C64Address.FromLabel("font_Body");
        ulong width = C64.Screen.FontTextWidth(text, font);
        C64.Screen.DrawFontText((320 - width) >> 1, row, text, font, color);
    }

    const uint White = 0x10, Grey = 0xF0, Yellow = 0x70, Red = 0xA0, Green = 0xD0;

    // The title over a slow turn above the plain. Returns true when fire was
    // pressed, false after a while.
    public static bool Title()
    {
        Audio.Song(AudioIds.SongTitle);
        Game.Start();
        Canvas.Init();
        Sky.Shown = true;
        Sky.Stage = 3;
        Gun.Stowed = true;
        Radio.Reset();
        Logo();
        Flight.X = 530;
        Flight.Z = 330;
        Flight.Height = 55;
        Flight.Pitch = 7;
        Flight.Turn(3000);
        uint text = 0;
        ulong shown = 2000;
        uint ticks = Sky.Elapsed();
        for (uint quarters = 0; quarters < 200; )
        {
            if (Fired())
                return true;
            C64.Random();
            ticks = Sky.Elapsed();
            Flight.Turn(Flight.Heading + (ulong)ticks * 14);
            shown += ticks;
            if (shown > 230)
            {
                shown = 0;
                quarters += 20;
                Radio.Say(Lines[text]);
                text = (text + 1) & 3;
            }
            Radio.Step(ticks);
            Panel.Step();
            View.Draw();
        }
        return false;
    }

    static readonly string[] Lines =
    {
        "Press FIRE to fly.  Joystick in port 2.",
        "Six beacons. One skimmer. Far too many moths.",
        "No moths were harmed. Some were annoyed.",
        "Written in C#. Yes, really. On this machine.",
    };

    // Into both buffers: rows 1-5, where the scene below never reaches.
    static void Logo()
    {
        C64.Screen.DrawImage(2, 1, C64Address.FromLabel("img_Logo"));
        ulong from = 0x2000 + 320;
        for (uint i = 0; i < 10; i++)
        {
            C64.CopyMemory(from + 0x2000, from, 160);
            from += 160;
        }
        C64.CopyMemory(0x6000 + 40, 0x0C00 + 40, 200);
    }

    static readonly string[] Tale =
    {
        "VAEL, A SLOW-TURNING MOON",
        "",
        "A storm has put out the six beacons that hold",
        "up the weather shield. The long night is coming,",
        "and with it the moths.",
        "",
        "You are Ilse Marrow. You have a skimmer, a gun,",
        "and a radio with Odd at the other end of it.",
        "",
        "CORES  fly low over them, three at a time",
        "BEACONS  pass close by with a core to light them",
        "MOTHS  drink the light. FIRE discourages them",
    };

    public static void Story()
    {
        Canvas.Still(140);
        Sky.Stage = 2;
        Radio.Reset();
        for (uint row = 0; row < 12; row++)
            Line(row + 1, Tale[row], row == 0 || row == 10 ? Yellow : row == 9 ? Green : row == 11 ? Red : Grey);
        Radio.Say("Light all six. FIRE when ready.");
        Wait(255);
    }

    // All six burn: the sky opens, then the reckoning.
    public static void Dawn()
    {
        Moths.Scorch();
        Audio.Song(AudioIds.SongDawn);
        Radio.Say("ALL SIX! Look at that sky, Ilse. LOOK at it!");
        ulong left = 420;
        while (left != 0)
        {
            uint ticks = Sky.Elapsed();
            left = left > ticks ? left - ticks : 0;
            Flight.Boost = 0;
            Flight.Step(Flight.Height < 220 ? JoystickButtons.Right | JoystickButtons.Down : JoystickButtons.Right, ticks);
            Sky.Stage = ((uint)left & 24) == 0 ? 5u : 6u;
            Blasts.Step(ticks);
            Radio.Step(ticks);
            Panel.Step();
            View.Draw();
        }
        Canvas.Still(110);
        Sky.Stage = 6;
        Line(2, "THE SHIELD HOLDS", White);
        Line(4, $"Night {Game.Night} survived", Yellow);
        ulong bonus = Game.Night * (ulong)100 + Game.Shield * (ulong)5;
        Line(6, $"Bonus {bonus}0", Green);
        Game.Score += bonus;
        Panel.Step();
        Line(8, "Odd has made soup. There is no time for soup.", Grey);
        Radio.Say("Vael turns. Here comes the next one.");
        Wait(40);
    }

    public static void GameOver()
    {
        Audio.Song(AudioIds.SongDark);
        Canvas.Still(90);
        Sky.Stage = 0;
        Line(2, "VAEL GOES DARK", Red);
        Line(4, $"Score {Game.Score}0", White);
        if (Game.Score > Game.Best)
        {
            Game.Best = Game.Score;
            Line(6, "The best anyone has flown!", Yellow);
        }
        else if (Game.Night == 1)
            Line(6, "The moths send flowers. They ate the flowers.", Grey);
        else
            Line(6, "They will name a wardrobe after you.", Grey);
        Panel.Step();
        Radio.Say("Ilse? ...Ilse? FIRE if you can hear me.");
        Wait(80);
    }
}
