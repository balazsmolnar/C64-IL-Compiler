using System;
using C64Lib;

namespace Demo;

// Small example project -- exercises the compiler end-to-end without the
// size/complexity of a full game. For the Hunchback game (previously here),
// see the Hunchback/ project.
//
// Two demos taking turns, about 25 seconds each: a wireframe globe
// (RotatingSphere.cs, hi-res) and a solid cube (RotatingCube.cs,
// multicolor), both spinning and bouncing, double buffered. Switching sets
// the other screen mode (which clears both buffers) and restarts the demo.
class Program
{
    // The KERNAL's jiffy clock ($A0-$A2, 60 ticks a second) keeps running:
    // the graphics routines' RAM interrupt handler still enters the
    // KERNAL's own. Its middle byte goes up every 256/60 = 4.3 seconds.
    const ulong JiffyMiddle = 0xA1;
    const uint TurnTicks = 6;       // about 25.6 seconds

    static void Main()
    {
        // Created with a plain `new` (no constructor body -- not supported,
        // see OpNewObj) and set up via Init().
        var cube = new RotatingCube();
        cube.Init();
        RotatingSphere.Init();
        // Both on light blue, border included.
        C64.Screen.SetBorderColor(Colors.LightBlue);
        for (;;)
        {
            // White lines (set pixels) on light blue, in both buffers'
            // matrices.
            C64.Screen.SetScreenMode(ScreenMode.Bitmap);
            C64.Screen.SetBitmapColors(0x1E);
            RotatingSphere.Start();
            uint start = C64.GetMemory(JiffyMiddle, 0);
            while (Running(start))
                RotatingSphere.Step();

            C64.Screen.SetScreenMode(ScreenMode.MultiColor);
            C64.Screen.SetBackgroundColor(Colors.LightBlue);
            // MatrixHigh=White(1), MatrixLow=Red(2) -- two of the cube's
            // three axis-pair face colors (RotatingCube.ColorX/Y/Z); the
            // third (ColorRam, Green) is filled below.
            C64.Screen.SetBitmapColors(0x12);
            // ColorRam ($D800, 1000 cells, one nibble each; FillMemory maxes
            // at 256 bytes/call, hence 4 calls) -- LightGreen for the Z faces.
            C64.FillMemory(0xD800UL, 0x0D, 250);
            C64.FillMemory(0xD800UL + 250UL, 0x0D, 250);
            C64.FillMemory(0xD800UL + 500UL, 0x0D, 250);
            C64.FillMemory(0xD800UL + 750UL, 0x0D, 250);
            cube.Start();
            start = C64.GetMemory(JiffyMiddle, 0);
            while (Running(start))
                cube.Step();
        }
    }

    static bool Running(uint start) => ((C64.GetMemory(JiffyMiddle, 0) - start) & 0xFF) < TurnTicks;
}
