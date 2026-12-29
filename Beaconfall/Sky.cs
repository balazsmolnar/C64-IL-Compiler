using C64Lib;

[assembly: RawAssembly(Order = 10, Resource = "sky.asm")]
[assembly: RawSprites(Resource = "sky.spr", Label = "Sky")]

namespace Beaconfall;

// The dusk behind the lines: glow, mountains, stars and the ringed planet,
// by the raster interrupt (sky.asm), which also keeps the time. It gets
// brighter with every beacon lit.
static class Sky
{
    // Read by sky.asm. The first three change on the screen together with the
    // picture they were set for (Canvas.End).
    public static uint Column;          // the 48-pixel column at the left edge, 0..19
    public static uint Offset;          // pixels of it that are off the screen
    public static uint HorizonRow;      // the pixel row the ground starts on, 20..150
    public static uint Stage;           // 0..6: the colours
    public static bool Shown;
    public static bool Moved;           // take the three over at once (a still picture)
    public static uint Picture;         // the buffer to show
    public static bool Swapped;         // it is on the screen
    public static bool Hit;             // the flash is a blow, not lightning
    public static uint Flash;           // video frames of it left
    public static uint Ticks;           // video frames so far

    // Video frames since the last call: what everything moves by, so the game
    // runs at the same speed however fast it is drawn.
    static uint lastTicks_;

    public static uint Elapsed()
    {
        uint now = Ticks;
        uint elapsed = now - lastTicks_;
        lastTicks_ = now;
        if (elapsed == 0)
            return 5;                   // only where there is no interrupt
        return elapsed > 12 ? 12 : elapsed;
    }

    // After SetScreenMode and Music.Install.
    public static void Install()
    {
        C64.FillMemory(0xDC0D, 0x7F, 1);        // no timer interrupts
        C64.CopyMemory(0x0314, C64Address.FromLabel("sky_vector"), 2);
        C64.FillMemory(0xD01B, 0xFF, 1);        // sprites: behind the lines,
        C64.FillMemory(0xD01C, 0, 1);           // hi-res, twice as wide
        C64.FillMemory(0xD01D, 0xFF, 1);
        C64.FillMemory(0xD017, 0xFF, 1);        // and as high
        C64.FillMemory(0xD012, 254, 1);
        C64.FillMemory(0xD011, 0x3B, 1);
        C64.FillMemory(0xD01A, 1, 1);           // raster interrupts
    }

    // Turned to face a heading, in 256ths of a byte angle: 960 pixels are a
    // full turn.
    public static void Face(ulong heading)
    {
        ulong pixels = (heading >> 6) - (heading >> 10);
        uint column = 0;
        while (pixels >= 192)
        {
            pixels -= 192;
            column += 4;
        }
        uint rest = (uint)pixels;
        while (rest >= 48)
        {
            rest -= 48;
            column++;
        }
        Column = column;
        Offset = rest;
    }

    public static void Lightning()
    {
        Hit = false;
        Flash = 3;
    }

    public static void Blow()
    {
        Hit = true;
        Flash = 8;
    }
}
