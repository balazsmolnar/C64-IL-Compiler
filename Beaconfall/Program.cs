using C64Lib;

[assembly: KernalRam]

namespace Beaconfall;

// Beaconfall: on Vael, a slow-turning moon, a storm has put out the six
// beacons that hold up the colony's weather shield. Ilse Marrow flies her
// skimmer across the Glass Plains to carry power cores to them before the
// long night falls. See README.md.
class Program
{
    static void Main()
    {
        C64.Screen.SetBorderColor(Colors.Black);
        C64.Screen.SetScreenMode(ScreenMode.Bitmap);
        Canvas.Init();
        Panel.Init();
        C64.Music.Install();
        Sky.Install();
        for (;;)
        {
#if BOT
            Fly(true);
#else
            if (Cards.Title())
            {
                Cards.Story();
                Fly(false);
            }
            else
                Fly(true);
#endif
        }
    }

    // A game, by the player; or a minute of one by the autopilot, which fire
    // ends.
    static void Fly(bool demo)
    {
        Game.Start();
        Open();
        ulong left = 3000;
#if BOT
        left = 0;
#endif
        while (!Game.Over)
        {
            uint ticks = Sky.Elapsed();
            JoystickButtons stick = C64.Joysticks.Joystick2.Pressed;
            if (demo)
            {
                if (Cards.Fired())
                    return;
                stick = Pilot.Fly();
                if (left != 0)
                {
                    if (left <= ticks)
                        return;
                    left -= ticks;
                }
            }
            Flight.Step(stick, ticks);
            Moths.Step(ticks);
            Blasts.Step(ticks);
            Gun.Step((stick & JoystickButtons.Fire) != 0, ticks);
            Game.Step(ticks);
            Radio.Step(ticks);
            Panel.Step();
            View.Draw();
            if (Game.Burning == Structures.Beacons)
            {
                Cards.Dawn();
                Game.NextNight();
                Open();
            }
        }
        if (!demo)
            Cards.GameOver();
    }

    static void Open()
    {
        Canvas.Init();
        Sky.Shown = true;
        Radio.Reset();
        Audio.Layer(0);
        Sky.Elapsed();
    }
}
