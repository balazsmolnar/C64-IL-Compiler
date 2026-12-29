using C64Lib;

namespace Beaconfall;

// The skimmer's gun: two bolts from the wing tips to the sights in the middle
// of the view. They are fast enough to have hit as they are fired.
static class Gun
{
    public static bool Stowed;          // during the title
    static uint wait_;                  // ticks to the next shot
    static uint flight_;                // the bolts': 0 = none, 1..3
    static uint chain_;                 // moths in a row
    static uint chainTime_;             // ticks left to add another

    public static void Reset()
    {
        Stowed = false;
        wait_ = 0;
        flight_ = 0;
        chainTime_ = 0;
    }

    public static void Step(bool trigger, uint ticks)
    {
        wait_ = wait_ > ticks ? wait_ - ticks : 0;
        chainTime_ = chainTime_ > ticks ? chainTime_ - ticks : 0;
        if (flight_ != 0)
            flight_ = (flight_ + 1) & 3;
        if (!trigger || wait_ != 0)
            return;
        wait_ = 12;
        flight_ = 1;
        Audio.Play(AudioIds.FxShot);
        uint moth = Moths.InSights();
        if (moth == Moths.Max)
            return;
        uint kind = Moths.Kind[moth];
        if (!Moths.Hit(moth))
        {
            Audio.Play(AudioIds.FxHit);
            return;
        }
        // The longer the chain, the more each is worth.
        chain_ = chainTime_ == 0 ? 1 : chain_ < 5 ? chain_ + 1 : 5;
        chainTime_ = 250;
        Game.Score += (kind == Moths.Queen ? 50u : 10u) * (ulong)chain_;
        Radio.Kill(kind, chain_);
    }

    // The bolts at each stage: how far each end is from the middle.
    static readonly uint[] EndX = { 112, 64, 32, 14 };
    static readonly uint[] EndY = { 80, 46, 23, 10 };

    public static void Draw()
    {
        if (Stowed)
            return;
        // The sights: red when a moth is in them.
        Colors color = Moths.InSights() != Moths.Max ? Colors.LightRed : Colors.LightGreen;
        if (Canvas.Add(18, 9, 4, 3, color))
        {
            C64.Screen.DrawLine(148, 84, 154, 84);
            C64.Screen.DrawLine(166, 84, 172, 84);
            C64.Screen.DrawLine(160, 75, 160, 79);
            C64.Screen.DrawLine(160, 89, 160, 93);
        }
        if (flight_ == 0)
            return;
        ulong x0 = EndX[flight_ - 1], x1 = EndX[flight_];
        ulong y0 = 84 + (ulong)EndY[flight_ - 1], y1 = 84 + (ulong)EndY[flight_];
        if (Canvas.AddBox((long)(160 - x0), (long)y1, (long)(160 - x1), (long)y0, Colors.Yellow))
            C64.Screen.DrawLine(160 - x0, y0, 160 - x1, y1);
        if (Canvas.AddBox((long)(160 + x1), (long)y1, (long)(160 + x0), (long)y0, Colors.Yellow))
            C64.Screen.DrawLine(160 + x1, y1, 160 + x0, y0);
    }
}
