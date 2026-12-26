using C64Lib;

namespace Catacombs;

class Program
{
    static uint px_, py_;       // the room the player is in (Maze.cs); rooms are always seen north-up
    static uint cell_;          // the same as a cell number

    // Where he stands in it: RoomProjection.cs says what these mean and how
    // they become a screen position.
    static uint roomX_, roomDepth_;
#if SCENE_TIMING || SCENE_TIMINGM
    static uint timing_;
#endif
    static uint playerHp_;
    static uint playerDamage_;  // 6 bare-handed, 12 the sword, 20 the axe
    static uint floor_;         // 1, 2, 3...
    static uint relics_;
    static uint held_;          // Controls bits of the last frame

    // The time a floor gives him, in ticks of 64 frames (1.3 s), before the
    // Reaper wakes.
    static uint frames_, time_;

    const uint PlayerMaxHp = 100;
    const uint UnarmedDamage = 6, SwordDamage = 12, AxeDamage = 20;
    const uint KillHeal = 20, PotionHeal = 40;
    const uint BiteDamage = 14, ReaperDamage = 16;
    const uint Speed = 1;       // room units per video frame: 2-3 pixels across, a smooth walk
    const uint ItemRadius = 11, ChestReach = 28, GuardianRadius = 20;   // screen pixels

    // Points, in tens.
    const uint RoomPoints = 1, SpiderPoints = 1, GoldPoints = 5, MimicPoints = 30, RelicPoints = 50;
    const uint GuardianPoints = 40, FlawlessPoints = 50;

    // Cached once per room entry (EnterRoom); HandleInput reads them.
    static bool westOpen_, eastOpen_, northOpen_, southOpen_;

    static void Main()
    {
        // Scene builds ("dotnet build -p:Scene=COMBAT", see Catacombs.csproj
        // and tools/catacombs-shot.ps1) boot straight into a state that
        // otherwise takes playing to reach.
#if SCENE_TECHDEMO
        TechDemo.Run(); // never returns: the graphics tech showcase (TechDemo.cs)
#endif
#if SCENE_ROOM4 || SCENE_DEADEND || SCENE_THEME0 || SCENE_THEME1 || SCENE_THEME2 || SCENE_THEME3 || SCENE_THEME4 || SCENE_THEME5 || SCENE_DOOROPEN || SCENE_SIDEOPEN || SCENE_ROOMTOUR
        RoomScenes.Run(); // never returns: the room scenes (RoomScenes.cs)
#endif
#if SCENE_CHARS
        CharScenes.Run(); // never returns: the sprite scenes, "-Scene CHAR_..." (CharScenes.cs)
#endif
#if SCENE_HUDFULL || SCENE_HUDMID || SCENE_HUDLOW || SCENE_HUDHALF
        HudScene.Run(); // never returns: the status panel in one fixed state (Hud.cs)
#endif
        // Title, a run, how it ended, and again.
        Audio.Init();
        Maze.Boot();
        Score.Boot();
        for (;;)
        {
            Audio.Song(AudioIds.SongTitle);
            GameFlow.BeforeGame();
            Play();
        }
    }

    // One run: floor after floor until the player is dead.
    static void Play()
    {
        playerHp_ = PlayerMaxHp;
        playerDamage_ = UnarmedDamage;
        Score.Init();
        floor_ = 0;
        do
        {
            floor_ = floor_ + 1;
#if SCENE_ENC1 || SCENE_ENC2 || SCENE_ENC3
            floor_ = 1;
#endif
            PlayFloor();
            GameFlow.AfterFloor(floor_);
        }
        while (GameFlow.Alive);
    }

    static void PlayFloor()
    {
        GameFlow.BeginFloor();
        Audio.Explore(floor_);
        Maze.Generate(floor_);
        px_ = 1;
        py_ = 1;
        relics_ = 0;
        frames_ = 0;
        time_ = floor_ == 1 ? 125u : floor_ == 2 ? 165u : 190u;
        held_ = Controls.Fire;          // (still down from the last screen)

        // Multicolour bitmap, black background and border: the pictures
        // bring their own colours.
        C64.Screen.SetScreenMode(ScreenMode.MultiColor);
        C64.Screen.SetBorderColor(Colors.Black);
        C64.Screen.SetBackgroundColor(Colors.Black);
        SpriteStage.Init(); // before everything that puts sprites on it
        Vermin.Init();
        Bubble.Init();
        Minimap.Init(); // the HUD: a new floor's map
        Hud.SetHealth(playerHp_);
        Hud.SetTreasure(0);
        Hud.SetWeapon(playerDamage_);

        roomX_ = RoomProjection.Center;
#if SCENE_TIMING
        roomX_ = 18;
#elif SCENE_TIMINGM
        roomX_ = 5;     // along the left wall, clear of the room's guardian
#endif
        roomDepth_ = 40;
        PlayerSprite.Init(RoomProjection.ScreenX(roomX_, roomDepth_), RoomProjection.ScreenY(roomDepth_));

        EnterRoom();
        Bubble.Say2("DEPTH", $"  {floor_}");
#if SCENE_COMBAT
        Feature.Place(Maze.Guardian, cell_, 0);
        Combat();
#endif
#if SCENE_DEATH
        playerHp_ = 0;
        Hud.SetHealth(0);
        PlayerDied(GameFlow.ByReaper); // the death in the room, then game over and the title (GameFlow.cs)
#endif
#if SCENE_ENCOUNTER
        Encounter.Scene(); // never returns: the encounter's states on a loop (Encounter.cs)
#endif
#if SCENE_TIMINGM
        Feature.Place(Maze.Guardian, cell_, 0);
#endif

        while (GameFlow.Playing)
        {
            C64.Screen.WaitForVBlank();
#if SCENE_TIMING || SCENE_TIMINGM
            C64.Screen.SetBorderColor(Colors.White); // the loop's work shows as a white band in the border
            TimingProbe.Start();
#endif
            DungeonView.Animate(); // torch flicker: first, while the beam is off screen
            DungeonView.Cue(DoorAt()); // the door the player stands at pulses
#if SCENE_TIMING || SCENE_TIMINGM
            TimingProbe.Mark(0);
#endif
            Vermin.Animate();
#if SCENE_TIMING || SCENE_TIMINGM
            TimingProbe.Mark(1);
#endif
            Feature.Animate();
#if SCENE_TIMING || SCENE_TIMINGM
            TimingProbe.Mark(2);
#endif
            SpriteStage.Update(); // animates the player, hands the sprites out
#if SCENE_TIMING || SCENE_TIMINGM
            TimingProbe.Mark(3);
#endif
            Hud.Tick();
#if SCENE_TIMING || SCENE_TIMINGM
            TimingProbe.Mark(4);
#endif
#if SCENE_PLAY
            if (floor_ < 4 && playerHp_ < 60)
                playerHp_ = 100;
            Bot.Think(px_, py_, roomX_, roomDepth_, relics_);
#endif
            HandleInput();
            Clock();
#if SCENE_TIMING || SCENE_TIMINGM
            C64.Screen.SetBorderColor(Colors.Black);
            TimingProbe.Mark(5);
            TimingProbe.Report();
#endif
        }
    }

    // The time running out, and what comes when it has.
    static void Clock()
    {
        frames_ = frames_ + 1;
        if ((frames_ & 63) != 0 || Vermin.Awake)
            return;
        time_ = time_ - 1;
        if (time_ == 12)
            Bubble.Say2("BRRR..", "COLD!");
        if (time_ == 0)
            WakeReaper();
    }

    static void WakeReaper()
    {
        if (Vermin.Awake)
            return;
        Vermin.Wake(floor_);
        Audio.Hurry(floor_);
        Hud.Skull(Hud.Laugh);
        Bubble.Say2("REAPER", "! RUN!");
    }

    // Draws the room once (never per frame: moving is sprite registers only)
    // and puts what is in it on the stage. Also after a duel.
    static void EnterRoom()
    {
        cell_ = Maze.Cell(px_, py_);
        westOpen_ = !Maze.WestIsWall(px_, py_);
        eastOpen_ = !Maze.EastIsWall(px_, py_);
        northOpen_ = !Maze.NorthIsWall(px_, py_);
        southOpen_ = !Maze.SouthIsWall(px_, py_);

        DungeonView.Render(px_, py_); // a whole picture, drawn with the screen blanked: nothing to clear first
        Minimap.Enter(px_, py_);
        Hud.Render();

        // The red rooms (the rust theme) would swallow his red cloak.
        PlayerSprite.Cloak = (Maze.Info(px_, py_) >> 5) == 3 ? (uint)Colors.Blue : (uint)Colors.Red;
        Feature.Place(Maze.ThingAt(cell_), cell_, playerDamage_ == UnarmedDamage ? 0u : 1u);
        Vermin.Vanish();
        UpdateSpritePosition();
        SpriteStage.Update();
    }

    static void UpdateSpritePosition()
    {
        PlayerSprite.SetPosition(RoomProjection.ScreenX(roomX_, roomDepth_), RoomProjection.ScreenY(roomDepth_));
    }

    // Moves the player in ROOM space while a direction is held (up/down and
    // left/right are separate axes, so two walk diagonally), then looks at
    // what he has walked into.
    static void HandleInput()
    {
        uint keys = Controls.Read();
        uint pressed = keys & (held_ ^ 255);
        held_ = keys;
#if SCENE_TIMING || SCENE_TIMINGM
        // Timing scenes: walk diagonally back and forth by themselves, the
        // most expensive frame (both coordinates re-projected every frame).
        timing_ = timing_ + 1;
        keys = (timing_ & 64) == 0 ? Controls.Up : Controls.Down;
#if SCENE_TIMING
        keys = keys | ((timing_ & 64) == 0 ? Controls.Right : Controls.Left);
#endif
#endif
        if ((keys & 15) != 0)
        {
            if ((keys & Controls.Up) != 0)
                roomDepth_ = roomDepth_ + Speed < RoomProjection.DepthMax ? roomDepth_ + Speed : RoomProjection.DepthMax;
            else if ((keys & Controls.Down) != 0)
                roomDepth_ = roomDepth_ > Speed ? roomDepth_ - Speed : 0;
            if ((keys & Controls.Left) != 0)
                roomX_ = roomX_ > Speed ? roomX_ - Speed : 0;
            else if ((keys & Controls.Right) != 0)
                roomX_ = roomX_ + Speed < RoomProjection.Width ? roomX_ + Speed : RoomProjection.Width;
            UpdateSpritePosition();
        }

        if (Vermin.Caught())
        {
            Vermin.Vanish();
            Bubble.Say("BOO!!");
            Hurt(ReaperDamage, GameFlow.ByReaper);
            return;
        }
        if (Vermin.Squashed())
        {
            Audio.Fx(AudioIds.FxSplat);
            Score.Prize(SpiderPoints);
        }
        if (Feature.Thing != Maze.Nothing)
        {
            if (Feature.IsGuardian)
            {
                if (SpriteStage.PlayerAtFeature(GuardianRadius))
                {
                    Combat();
                    return;
                }
            }
            else if (SpriteStage.PlayerAtFeature(ItemRadius))
            {
                Touch();
                return;
            }
        }

        if ((pressed & Controls.Fire) != 0)
        {
            uint door = DoorAt();
            if (door != 0)
                CrossDoor(door);
            else
                Whack();
        }
    }

    // Fire, away from a door: he swings at whatever is within reach.
    static void Whack()
    {
        uint thing = Feature.Thing;
        if ((thing == Maze.Chest || thing == Maze.Mimic) && SpriteStage.PlayerAtFeature(ChestReach))
        {
            PlayerSprite.Strike();
            if (thing == Maze.Chest)
            {
                Touch();
                return;
            }
            // He saw the teeth: it never knew what hit it.
            Audio.Fx(AudioIds.FxCrit);
            Maze.Take(cell_);
            Feature.Clear();
            Hud.Skull(Hud.Wink);
            Score.Prize(MimicPoints);
            return;
        }
        Quips.Pointless();
    }

    // He is standing on the thing in the room.
    static void Touch()
    {
        uint thing = Feature.Thing;
        if (thing > Maze.Weapon)
            return;                     // an open chest, a mimic having its nap
        Maze.Take(cell_);

        if (thing == Maze.Mimic)
        {
            Feature.Open();
            Audio.Fx(AudioIds.FxChomp);
            Bubble.Say2("IT BIT", " ME!!");
            Hurt(BiteDamage, GameFlow.ByMimic);
            return;
        }
        if (thing == Maze.Chest)
        {
            // Gold, or a snack.
            Feature.Open();
            uint r = C64.Random();
            if (r > 200)
            {
                Heal(PotionHeal, "CHEESE");
                return;
            }
            Audio.Coin(Score.Streak);
            Hud.Skull(Hud.Wink);
            Score.Prize(10 + (r & 15));
            return;
        }

        Feature.Clear();
        if (thing == Maze.Gold)
        {
            Audio.Coin(Score.Streak);
            Score.Prize(GoldPoints);
        }
        else if (thing == Maze.Potion)
            Heal(PotionHeal, "*HIC!*");
        else if (thing == Maze.Chicken)
            Heal(PlayerMaxHp, "YUM!!");
        else if (thing == Maze.Weapon)
        {
            playerDamage_ = playerDamage_ == UnarmedDamage ? SwordDamage : AxeDamage;
            Hud.SetWeapon(playerDamage_);
            Audio.Fx(AudioIds.FxWeapon);
            Bubble.Say(playerDamage_ == AxeDamage ? "CHOP!" : "STABBY");
        }
        else
        {
            relics_ = relics_ + 1;
            Hud.SetTreasure(relics_);
            Audio.Fx(AudioIds.FxPickup);
            Hud.Skull(Hud.Wink);
            Score.Prize(RelicPoints);
            // The last one is the one He was sitting on.
            if (relics_ == GameFlow.Relics)
                WakeReaper();
        }
    }

    static void Heal(uint points, string remark)
    {
        playerHp_ = playerHp_ + points > PlayerMaxHp ? PlayerMaxHp : playerHp_ + points;
        Hud.SetHealth(playerHp_);
        Audio.Fx(AudioIds.FxGulp);
        Bubble.Say(remark);
    }

    static void Hurt(uint damage, uint cause)
    {
        Audio.Fx(AudioIds.FxHurt);
        PlayerSprite.Hurt();
        Hud.Skull(Hud.Laugh);
        Score.Streak = 1;
        playerHp_ = playerHp_ > damage ? playerHp_ - damage : 0;
        Hud.SetHealth(playerHp_);
        if (playerHp_ == 0)
            PlayerDied(cause);
    }

    // Which door (DungeonView's door bit) the player stands at, 0 if none.
    static uint DoorAt()
    {
        if (roomDepth_ >= RoomProjection.DepthMax && northOpen_ && NearCenterX())
            return DungeonView.North;
        if (roomDepth_ == 0 && southOpen_ && NearCenterX())
            return DungeonView.South;
        if (roomDepth_ >= SideDoorNear && roomDepth_ <= SideDoorFar)
        {
            if (roomX_ == 0 && westOpen_)
                return DungeonView.West;
            if (roomX_ >= RoomProjection.Width && eastOpen_)
                return DungeonView.East;
        }
        return 0;
    }

    // The side doors' opening on the floor, in room depth (art/room_art.py:
    // the opening spans y 131-145 at the wall's foot), and its middle, where
    // a player coming through a side door arrives.
    const uint SideDoorNear = 42, SideDoorFar = 80, SideDoorMid = 61;

    // Through a door: he arrives on the other side of the wall he crossed.
    static void CrossDoor(uint door)
    {
        Bubble.Off();
        Audio.Fx(AudioIds.FxDoor);
        if (door == DungeonView.South)
        {
            Step(px_, py_ + 1, RoomProjection.Center, RoomProjection.DepthMax);
            return;
        }
        AnimateDoorOpening(door);
        if (door == DungeonView.North)
            Step(px_, py_ - 1, RoomProjection.Center, 0);
        else if (door == DungeonView.West)
            Step(px_ - 1, py_, RoomProjection.Width, SideDoorMid);   // in by the new room's east door
        else
            Step(px_ + 1, py_, 0, SideDoorMid);                      // in by its west door
    }

    static bool NearCenterX()
    {
        uint dx = roomX_ > RoomProjection.Center ? roomX_ - RoomProjection.Center : RoomProjection.Center - roomX_;
        return dx < 20;
    }

    // Plays a door (north, west or east) swinging open (DungeonView.OpenDoor:
    // two steps, ten frames apart) before the player steps through, with the
    // room's own animation and the sprites kept going meanwhile.
    static void AnimateDoorOpening(uint door)
    {
        for (uint i = 0; i < 30; i++)
        {
            C64.Screen.WaitForVBlank();
            DungeonView.Animate();
            if (i == 0)
                DungeonView.OpenDoor(door, 0);
            if (i == 10)
                DungeonView.OpenDoor(door, 1);
            Vermin.Animate();
            SpriteStage.Update();
        }
    }

    // Into room (newPx, newPy), at the given spot.
    static void Step(uint newPx, uint newPy, uint entryRoomX, uint entryRoomDepth)
    {
        px_ = newPx;
        py_ = newPy;
        roomX_ = entryRoomX;
        roomDepth_ = entryRoomDepth;
        EnterRoom();
        Score.Add(RoomPoints);
        if (relics_ == GameFlow.Relics && cell_ == Maze.Start)
        {
            // Out, with everything: what is left of the time and of him is
            // worth something too.
            if (!Vermin.Awake)
                Score.Add(time_);
            Score.Add(playerHp_);
            GameFlow.Escaped();
        }
        else if (Feature.IsGuardian)
            Quips.Afraid((Feature.Thing >> 2) & 3);
        else if (Feature.Thing == Maze.Relic)
            Bubble.Say("SHINY!");
    }

    // The duel with the room's guardian (Encounter.cs).
    static void Combat()
    {
        Bubble.Off();
        Audio.CombatStart();
        uint skill = (Feature.Thing >> 2) & 3;
        playerHp_ = Encounter.Fight(Feature.Thing, floor_, playerHp_, playerDamage_);
        held_ = Controls.Fire;
        if (playerHp_ != 0)
        {
            // A guardian slain is a breath caught: two half hearts back.
            Maze.Take(cell_);
            playerHp_ = playerHp_ < PlayerMaxHp - KillHeal ? playerHp_ + KillHeal : PlayerMaxHp;
            Hud.SetHealth(playerHp_);
        }
        // No blank: the HUD stays on screen (DungeonView blanks the viewport
        // redraw itself). A dead player falls where he stood, in the room.
        EnterRoom();
        if (playerHp_ == 0)
        {
            PlayerDied(GameFlow.ByGuardian);
            return;
        }
        uint points = GuardianPoints * (skill + 1);
        if (Encounter.Flawless)
            points = points + FlawlessPoints;
        Score.Prize(points);
    }

    // The player falls where he stands and the room slowly darkens around
    // the body; then the run is over. Nothing is reset here: the next run's
    // Play sets everything up again.
    static void PlayerDied(uint cause)
    {
        Bubble.Off();
        Audio.PlayerDied();
        PlayerSprite.Fall();
        for (uint f = 0; f < 120; f++) // he lies there, the torch's ember cooling off
        {
            C64.Screen.WaitForVBlank();
            SpriteStage.Update();
            Hud.Tick();
        }
#if !SCENE_TIMING && !SCENE_TIMINGM
        TitleScreen.FadeOut(20); // the room dies around the body, two seconds
#endif
        GameFlow.Lose(cause);
    }
}
