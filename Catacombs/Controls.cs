using C64Lib;

namespace Catacombs;

// What the player is pressing: W/A/S/D and SPACE, or the joystick in port 2,
// as one set of bits (the joystick's own).
static class Controls
{
    public const uint Up = 1, Down = 2, Left = 4, Right = 8, Fire = 16;

    public static uint Read()
    {
#if SCENE_PLAY
        return Bot.Keys;                // a scene build that plays by itself (Bot.cs)
#else
        uint k = (uint)C64.Joysticks.Joystick2.Pressed;
        if (C64.IsKeyPressed(Keys.W))
            k = k | Up;
        if (C64.IsKeyPressed(Keys.S))
            k = k | Down;
        if (C64.IsKeyPressed(Keys.A))
            k = k | Left;
        if (C64.IsKeyPressed(Keys.D))
            k = k | Right;
        if (C64.IsKeyPressed(Keys.Space))
            k = k | Fire;
        return k;
#endif
    }
}
