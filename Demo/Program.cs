using System;
using C64Lib;

namespace Demo;

// Small example project -- exercises the compiler end-to-end without the
// size/complexity of a full game. For the Hunchback game (previously here),
// see the Hunchback/ project.
//
// Four 3D demos taking turns, 10 seconds each, all on light blue and
// double buffered: a wireframe globe (RotatingSphere.cs, hi-res), a solid
// cube (RotatingCube.cs, multicolor), a flat-shaded icosahedron
// (Icosahedron.cs, multicolor) and a warp-speed starfield (Starfield.cs,
// hi-res). Switching sets the screen mode again (which clears both
// buffers) and restarts the demo.
class Program
{
    // The KERNAL's jiffy clock ($A0-$A2, 60 ticks a second) keeps running:
    // the graphics routines' RAM interrupt handler still enters the
    // KERNAL's own. Its lower two bytes count jiffies for 18 minutes.
    const ulong JiffyMiddle = 0xA1;
    const ulong JiffyLow = 0xA2;
    const ulong TurnJiffies = 600;  // 10 seconds

    static void Main()
    {
        // Created with a plain `new` (no constructor body -- not supported,
        // see OpNewObj) and set up via Init().
        var cube = new RotatingCube();
        cube.Init();
        // The others build their tables when their turn starts and drop
        // them when it ends: the heap (about 2 KB in the double-buffered
        // layout) holds one demo's tables at a time. The heap only gets
        // freed space back when it is compacted, which GC.Collect does.
        C64.Screen.SetBorderColor(Colors.LightBlue);
        for (;;)
        {
            HiRes();
            RotatingSphere.Start();
            ulong start = Now();
            while (Running(start))
                RotatingSphere.Step();
            RotatingSphere.End();
            GC.Collect();

            // MatrixHigh=White(1), MatrixLow=Red(2), ColorRam=LightGreen:
            // the cube's three axis-pair face colors (RotatingCube.ColorX/Y/Z).
            MultiColor(0x12, 0x0D);
            cube.Start();
            start = Now();
            while (Running(start))
                cube.Step();

            // Yellow, orange and brown: the icosahedron's three shades.
            MultiColor(0x78, 0x09);
            Icosahedron.Start();
            start = Now();
            while (Running(start))
                Icosahedron.Step();
            Icosahedron.End();
            GC.Collect();

            HiRes();
            Starfield.Start();
            start = Now();
            while (Running(start))
                Starfield.Step();
            Starfield.End();
            GC.Collect();
        }
    }

    // White lines (set pixels) on light blue, in both buffers' matrices.
    static void HiRes()
    {
        C64.Screen.SetScreenMode(ScreenMode.Bitmap);
        C64.Screen.SetBitmapColors(0x1E);
    }

    // matrix: MatrixHigh/MatrixLow colors (high/low nibble); colorRam: the
    // ColorRam color, in all of $D800 (1000 cells, one nibble each;
    // FillMemory maxes at 256 bytes a call, hence 4 calls).
    static void MultiColor(uint matrix, uint colorRam)
    {
        C64.Screen.SetScreenMode(ScreenMode.MultiColor);
        C64.Screen.SetBackgroundColor(Colors.LightBlue);
        C64.Screen.SetBitmapColors(matrix);
        C64.FillMemory(0xD800UL, colorRam, 250);
        C64.FillMemory(0xD800UL + 250UL, colorRam, 250);
        C64.FillMemory(0xD800UL + 500UL, colorRam, 250);
        C64.FillMemory(0xD800UL + 750UL, colorRam, 250);
    }

    // The interrupt can tick the clock between the two reads: read the
    // middle byte again, and once more if it moved.
    static ulong Now()
    {
        uint middle, low;
        do
        {
            middle = C64.GetMemory(JiffyMiddle, 0);
            low = C64.GetMemory(JiffyLow, 0);
        } while (middle != C64.GetMemory(JiffyMiddle, 0));
        return ((ulong)middle << 8) + low;
    }

    static bool Running(ulong start) => Now() - start < TurnJiffies;
}
