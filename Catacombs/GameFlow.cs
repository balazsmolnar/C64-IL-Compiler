using C64Lib;

namespace Catacombs;

// How a run goes. Program.Play plays floor after floor: a floor ends when
// the player is back at the entrance with all three relics (Escaped), the
// run ends when he dies (Lose). There is no last floor: the question is how
// deep, and for how many points.
//
// Scene builds (-p:Scene=NAME, see Catacombs.csproj) skip the title, so other
// scenes still boot straight into their state. The scenes of this file:
//   GAMEOVER, CLEARED  boot into that screen and stay on it
//   RESTART            200 runs back to back, then the title: a run that
//                      leaked heap would stop with an OUT OF MEMORY fault
//   DEATH              (in Program.Play) the player dies in the first room:
//                      the fall, the fade, game over, then the title
//   PLAY               (Bot.cs) the game plays itself, floor after floor
static class GameFlow
{
    public const uint Relics = 3;       // on every floor

    // What killed him (TitleScreen's epitaphs).
    public const uint ByGuardian = 0, ByMimic = 1, ByReaper = 2;

    const uint Going = 0, FloorDone = 1, Dead = 2;
    static uint state_;
    public static uint Cause;
#if SCENE_RESTART
    static uint runs_;
#endif

    public static bool Playing => state_ == Going;
    public static bool Alive => state_ != Dead;

    public static void BeforeGame()
    {
#if SCENE_GAMEOVER
        Score.Init();
        Score.Add(253);
        Score.Close();
        Cause = ByMimic;
        TitleScreen.Show(TitleScreen.GameOver, 2);
#elif SCENE_CLEARED
        Score.Init();
        Score.Add(253);
        TitleScreen.Show(TitleScreen.Cleared, 1);
#elif SCENE_RESTART
        runs_ = runs_ + 1;
        if (runs_ > 200)
            TitleScreen.Show(TitleScreen.Title, 0);
#elif !SCENE
        TitleScreen.Show(TitleScreen.Title, 0);
#endif
    }

    public static void BeginFloor()
    {
        // This runtime only frees memory when asked, and a floor's Init
        // methods and every duel allocate their arrays anew: without this
        // the object table is full after some 30 floors (checked with the
        // RESTART scene: a red border and a halt).
        System.GC.Collect();
        state_ = Going;
#if SCENE_RESTART
        if (runs_ <= 200)
            state_ = Dead;
#endif
    }

    // Out of the maze, back to the screens: the dead man's, or the way down.
    public static void AfterFloor(uint floor)
    {
#if SCENE_TIMING || SCENE_TIMINGM
        return;                         // (no room for the screens next to the timing readout)
#elif SCENE_RESTART
        if (runs_ <= 200)
            return;
#endif
#if !SCENE_TIMING && !SCENE_TIMINGM
#if SCENE_PLAY
        TitleScreen.Timer = 200;        // (the screen goes by itself)
#endif
        TitleScreen.FadeOut(2);
        if (state_ == Dead)
        {
            Score.Close();
            TitleScreen.Show(TitleScreen.GameOver, floor);
        }
        else
        {
            C64.Music.Play(AudioIds.SongExplore);           // (at its own pace again)
            C64.Music.Interrupt(AudioIds.SongVictory);      // the fanfare
            TitleScreen.Show(TitleScreen.Cleared, floor);
        }
#endif
    }

    public static void Lose(uint cause)
    {
        Cause = cause;
        state_ = Dead;
    }

    public static void Escaped()
    {
        state_ = FloorDone;
    }
}
