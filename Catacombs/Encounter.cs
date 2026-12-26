using C64Lib;

// The encounter screen's assets (art/encounter_art.py makes all of them).
// The portrait is symmetric: only its left half is stored, pixels and
// colours as two images so the pixels can be put up unseen.
[assembly: RawImage(Resource = "enc_base_px.img", Label = "EncPixels")]
[assembly: RawImage(Resource = "enc_base_col.img", Label = "EncColours")]
// Each guardian's name plate and its own one-sided marks (full width, drawn
// after the mirror).
[assembly: RawImage(Resource = "enc_kind0.img", Label = "EncKind0")]
[assembly: RawImage(Resource = "enc_kind1.img", Label = "EncKind1")]
[assembly: RawImage(Resource = "enc_kind2.img", Label = "EncKind2")]
[assembly: RawImage(Resource = "enc_kind3.img", Label = "EncKind3")]
// Hi-res sprite frames, in two sheets (the first is the last that fits in
// the 64 frames that cost no memory). Enc: 0 eye, 1 eye narrowed, 2-3 the
// player's blade stroke, 4-5 the guardian's claws, 6 "CRIT!", 7 a spark.
// EncArm: 0-1 the sword and the axe the player holds up, 2-3 the claws
// mirrored, 4-5 an ember the guardian spits.
[assembly: RawSprites(Order = 20, Resource = "enc_sprites.spr", Label = "Enc")]
[assembly: RawSprites(Order = 21, Resource = "enc_arm.spr", Label = "EncArm")]

// Colour tables (art/src/enc_tables.txt lists what encounter_art.py made):
//   pal_EncKind  one per guardian for Screen.RemapCellColors: the bone as
//                it is, rotten green, the iron run red, cold and violet.
//                Each maps its results to themselves, so it can be applied
//                again over cells it already changed.
//   pal_EncEyes  per guardian, four eye colours from dim to white-hot.
//   pal_EncTorch the flame's three colours rotated (white, yellow, orange).
//   pal_EncFlash light and dark swapped; applied twice it is undone.
//   pal_EncFade  one step darker; applied over and over it ends in black.
[assembly: RawAssembly(Asm = @"
pal_EncKind  .byte 0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15
             .byte 0,1,5,3,4,5,9,13,9,9,10,11,12,13,5,15
             .byte 0,1,2,3,4,5,9,7,8,9,10,2,12,13,10,15
             .byte 0,1,4,3,4,5,6,15,4,6,10,11,12,13,4,15
pal_EncEyes  .byte 2,8,7,1, 5,13,7,1, 2,10,7,1, 4,14,3,1
pal_EncTorch .byte 0,7,2,3,4,5,6,8,1,9,10,11,12,13,14,15
pal_EncFlash .byte 0,9,10,11,5,4,14,12,15,1,2,3,7,13,6,8
pal_EncFade  .byte 0,15,9,14,6,11,0,8,9,0,2,0,11,5,4,12
")]

namespace Catacombs;

// The fight with a room's guardian, as a full-viewport scene (rows 0-20; the
// status panel below belongs to the HUD). Program.Combat calls Fight and
// gets the player's remaining health back.
//
// A duel in real time. The player stands below the guardian, seen from
// behind, and moves left and right (A, D):
//
//   The blade   Hold SPACE and the weapon rises over his head (meanwhile he
//               moves at half speed); let go and he strikes. Only a blow
//               from right under the skull reaches it: from anywhere else
//               it cuts the air. Let go too early and the guardian turns
//               the blow aside. Let go in the few frames the steel flashes
//               white (a ping sounds) and the blow lands, lightly: the
//               guardian is on its guard. Hold on too long and the arm
//               sinks.
//   The embers  The guardian spits embers from its eyes, a few at a time,
//               and they burn the player where they fall on him. The first
//               guardian only lets them drop; the others aim at him, and
//               the last two also throw pairs that cross right under the
//               skull, where the player has to stand to strike.
//   The claws   It growls, its eyes narrow and heat up from dim to white,
//               and its claws rise on the side they will sweep: most of
//               the floor on that side (from the third guardian on also
//               the middle, from overhead; the last one feints). Be out of
//               their way when they come down.
//   The opening A guardian whose claws missed reels, its eyes guttering:
//               now ANY blow from under it lands with the weapon's whole
//               weight, and one let go on the flash is a critical hit for
//               twice that.
//
// How fast and hard a guardian strikes is its SKILL (0-3), which grows with
// the floor and is not tied to its looks (its KIND); below the fourth floor
// they all hit harder still. All of them speed up when nearly dead.
//
// Sprites: 0 the weapon he holds up, 1-2 the player himself (the multicolour
// top and legs he walks the maze with, seen from behind); 3-5 the embers,
// or 3-4 the claws (at double size) and 5 the spark of a parried blow; 6-7
// the guardian's burning eyes, which for a moment at a time become the
// player's blade stroke or "CRIT!".
//
// Written for size: this compiler spends some 30 bytes on a method's entry
// and exit and 6 on each read of a parameter or local (4 for a static
// field), so there are few methods, with few parameters.
static class Encounter
{
    const uint MaxHp = 30;                   // the bar is drawn for 30 points, 4 pixels each
    const uint EyeX = 149, EyeGap = 46, EyeY = 117;
    // frames (see the sheets above)
    const uint Stroke = 2, Claws = 4, CritText = 6, Spark = 7;
    const uint ClawsMirrored = 2, Ember = 4;    // in EncArm (0-1: the sword, the axe)

    // The blade: how long SPACE has been held, in frames.
    const uint Feeble = 12;                  // let go before this: no blow at all
    const uint GlintLo = 26, GlintHi = 33;   // the flash: let go now
    const uint Spent = 44;                   // the arm sinks back

    // Across, everything is placed by its middle, x 0-255: 128 is right
    // under the skull (bitmap x 160); a sprite's x is this + Left.
    const uint Left = 44;
    const uint Middle = 128, Reach = 14;     // a blow lands from within Reach of Middle
    const uint MinX = 24, MaxX = 232;        // the player's way, between the torches
    const uint PlayerY = 158;                // sprite y of his top half (his feet at the name plate)
    const uint EyeL = 105, EyeR = 151, EyeTop = 127;    // the eyes' middles: where embers start

    const uint Watch = 0, WindUp = 1, Open = 2, Volley = 3;     // what the guardian is doing

    static uint kind_;       // which guardian: 0-3
    static uint skill_;      // how good it is at this: 0-3
    static uint fury_;       // damage on top, deep down
    public static bool Flawless;    // the player came out of it unhurt
    static uint bar_;        // hit points the bar shows
    static uint tick_;
    static bool eyes_;       // the sprites are the eyes right now, and Idle keeps them burning
    static ulong tint_;      // this guardian's colour table
    static ulong eyeRamp_;   // its eye colours

    static uint hp_;         // the guardian's health
    static uint player_;     // the player's
    static uint power_;      // damage of a blow on the flash; a blow into an opening does twice that
    static uint weapon_;     // 0 fist, 1 sword, 2 axe
    static uint charge_;     // frames SPACE has been held
    static uint px_;         // where the player stands
    static uint walk_;       // his walk cycle
    static uint inv_;        // frames left that he cannot be burnt again (he blinks)
    static uint cloak_;      // his cloak: red, blue in front of the red guardian
    static uint hop_;        // frames left of the hop he makes when he is hurt
    static uint look_;       // frames left of the guardian's side-eye at a blow that missed it
    static uint lookX_;      //   which way it looks: a few pixels left (wraps) or right
    static uint phase_;      // Watch, WindUp, Open, Volley
    static uint clock_;      // frames left of it
    static uint side_;       // the claws wound up: 1 from the left, 2 from the right, 3 from overhead
    static bool feint_;      // ...and they will change sides at the last moment
    static uint shots_;      // embers left to spit in this volley
    static bool eye_;        // which eye spits next
    static bool done_;
    static uint[] bx_, by_;  // the embers (3): where, by their middles; by_ 0 = none
    static uint[] bdx_, bdy_;    //   and how fast, per frame (bdx_ 255 = one pixel left)
    // Sprites.PlaceGroup data: the weapon, his top and legs (0-11); the
    // embers (12-23, one sprite each; the last one's is also the spark's);
    // the claws (24-31)
    static uint[] parts_;
#if SCENE
    static uint bot_;
    static bool dodge_;
#endif

    // Returns the player's health after the fight: 0 = the player died, the
    // guardian lives; anything else = the guardian is dead.
    // `guardian`: kind + 4 * skill (Maze.Guardian's low bits).
    public static uint Fight(uint guardian, uint floor, uint playerHp, uint playerDamage)
    {
        kind_ = guardian & 3;
        skill_ = (guardian >> 2) & 3;
        fury_ = floor < 4 ? 0u : floor < 10 ? floor - 3 : 7u;
        Flawless = true;
        hp_ = MaxHp;
        bar_ = MaxHp;
        player_ = playerHp;
        weapon_ = playerDamage / 10;            // 6, 12, 20: as the HUD picks its icon
        power_ = 2 + weapon_;                   // 2, 3, 4 of the guardian's 30
        Enter();
        Duel();
        Leave();
        return player_;
    }

    // ---- the duel ----

    // What the player is pressing: 1 D (right), 2 A (left), plus 8 for SPACE.
    static uint Input()
    {
        uint k = 0;
#if SCENE
        // Scene builds fight by themselves (no keypresses): a fair player,
        // who lets go too early one time in four, misses one sweep of the
        // claws in four and sidesteps the embers about him.
#if !SCENE_ENCLOSE
        if (charge_ < bot_)
            k = 8;
        else
            bot_ = (C64.Random() & 3) == 0 ? 18u : GlintLo + 2;
#endif
        uint goal = Middle;
#if !SCENE_ENCLOSE
        if (phase_ == WindUp && clock_ < 14 && dodge_)
            goal = side_ == 1 ? 200u : side_ == 2 ? 56u : px_ < Middle ? 60u : 196u;
        for (uint i = 0; i < 3; i++)
        {
            uint y = by_[i];
            if (y != 0 && y < 180 && bx_[i] - px_ + 12 < 24)
                goal = bx_[i] < px_ ? px_ + 24 : px_ - 24;
        }
#endif
        if (px_ + 2 < goal)
            k = k | 1;
        if (px_ > goal + 2)
            k = k | 2;
#else
        uint pressed = Controls.Read();
        if ((pressed & Controls.Right) != 0)
            k = 1;
        if ((pressed & Controls.Left) != 0)
            k = k | 2;
        if ((pressed & Controls.Fire) != 0)
            k = k | 8;
#endif
        return k;
    }

    // Until one of the two is dead. (One loop condition and no break: this
    // compiler's loops have one exit.)
    static void Duel()
    {
        done_ = false;
        phase_ = Watch;
        clock_ = 70;
        while (!done_)
        {
            Idle(1);
            uint keys = Input();

            // the blade
            if (keys >= 8)
            {
                charge_ = charge_ + 1;
                if (charge_ == GlintLo)
                    Audio.Fx(AudioIds.FxReady);
                if (charge_ == Spent)
                    charge_ = 0;
            }
            else if (charge_ != 0)
            {
                Strike();
            }

            if (!done_)
            {
                Player(keys);
                Embers();
                if (!done_)
                    Guardian();
            }
        }
    }

    // The player (sprites 0-2): he walks with A and D, slower with the
    // weapon raised. The weapon rises with the charge; its steel is dull,
    // then bright, then flashes white for the frames that count, then is
    // spent and shakes.
    static void Player(uint keys)
    {
        uint x = px_;
        uint speed = charge_ != 0 ? 1u : 2u;
        if ((keys & 1) != 0 && x < MaxX)
            x = x + speed;
        if ((keys & 2) != 0 && x > MinX)
            x = x - speed;
        uint legs = 1;                          // standing
        if (x != px_)
        {
            walk_ = walk_ + 1;
            legs = (walk_ >> 2) & 3;            // contact, passing, contact, passing
        }
        px_ = x;
        if (inv_ != 0)
            inv_ = inv_ - 1;

        uint c = charge_;
        uint color = (uint)Colors.Grey2;
        if (c >= Feeble)
            color = (uint)Colors.Grey3;
        if (c >= GlintLo)
            color = (c & 2) == 0 ? (uint)Colors.White : (uint)Colors.Yellow;
        uint shake = 0;
        if (c > GlintHi)
        {
            color = (uint)Colors.Orange;
            shake = c & 2;                      // held too long: the arm shakes
        }
        parts_[0] = 8 + shake;
        parts_[1] = 241 - (c >> 1);             // over his head (dy wraps), rising
        parts_[3] = color;
        parts_[7] = SpriteStage.Multi | ((inv_ & 4) != 0 ? (uint)Colors.White : cloak_);
        parts_[10] = SpriteStage.Mc + Frame.Legs + legs;
        uint y = PlayerY;
        if (hop_ != 0)
        {
            hop_ = hop_ - 1;                    // ouch: up 8 pixels and down again
            uint h = hop_ > 5 ? 10 - hop_ : hop_;
            y = y - (h << 1);
        }
        C64.Sprites.PlaceGroup(0, 3, (ulong)x + Left, y, parts_, 0);
    }

    // The embers fall (sprites 3-5); one that falls on the player burns him.
    static void Embers()
    {
        uint frame = (uint)C64Address.FromLabel("frm_EncArm") + Ember + ((tick_ >> 2) & 1);
        uint on = 0;
        uint bit = 8;
        for (uint i = 0; i < 3; i++)
        {
            uint y = by_[i];
            if (y != 0)
            {
                y = y + bdy_[i];
                uint x = bx_[i] + bdx_[i];
                bx_[i] = x;
                if (y > 204 || x - 8 > 240)
                {
                    y = 0;                      // gone into the floor or the dark
                }
                else if (inv_ == 0 && y > 161 && y < 197 && x - px_ + 8 < 16)
                {
                    y = 0;
                    Hurt(3 + skill_);
                }
                else
                {
                    uint o = 12 + (i << 2);
                    parts_[o + 2] = frame;
                    parts_[o + 3] = (tick_ & 2) == 0 ? (uint)Colors.White : C64.GetMemory(eyeRamp_, 2);
                    C64.Sprites.PlaceGroup(3 + i, 1, (ulong)x + Left, y - 12, parts_, o);
                    on = on | bit;
                }
                by_[i] = y;
            }
            bit = bit << 1;
        }
        if (phase_ != WindUp)
            Show(0xC7, on);
    }

    // Shows / hides sprites: those in `keep` stay as they are, those in `on`
    // are shown.
    static void Show(uint keep, uint on)
    {
        C64.Sprites.VisibleMask = (C64.Sprites.VisibleMask & keep) | on;
    }

    // The player is burnt or clawed: he flashes, the dark flashes red.
    static void Hurt(uint damage)
    {
        Audio.Fx(AudioIds.FxHurt);
        damage = damage + fury_;
        player_ = player_ <= damage ? 0 : player_ - damage;
        Hud.SetHealth(player_);
        Hud.Skull(Hud.Laugh);
        Flawless = false;
        Score.Streak = 1;
        charge_ = 0;                // the arm is knocked down
        inv_ = 40;
        hop_ = 10;
        done_ = player_ == 0;
        Shake(2, Colors.Red);
    }

    // SPACE was let go with the weapon raised.
    static void Strike()
    {
        uint c = charge_;
        charge_ = 0;
        if (c < Feeble)
            return;
        bool keen = c >= GlintLo && c <= GlintHi;

        // the weapon flies up at the skull
        for (uint i = 1; i < 4; i++)
        {
            C64.Sprites.PlaceGroup(0, 1, (ulong)px_ + Left, PlayerY - (i << 4), parts_, 0);
            Idle(1);
        }
        if (px_ - (Middle - Reach) >= Reach + Reach)
        {
            // Not under it: the blow cuts the air, and the guardian gives
            // him a long, narrow look.
            Audio.Fx(AudioIds.FxDodge);
            look_ = 60;
            lookX_ = px_ < Middle ? 252u : 4u;
            return;
        }

        if (phase_ != Open && !keen)
        {
            // Turned aside: a spark off the bone, and nothing else.
            Audio.Fx(AudioIds.FxClang);
            by_[2] = 0;                         // (the spark takes the last ember's sprite)
            parts_[22] = (uint)C64Address.FromLabel("frm_Enc") + Spark;
            parts_[23] = (uint)Colors.Yellow;
            C64.Sprites.PlaceGroup(5, 1, 160, 109, parts_, 20);
            Show(0xFF, 0x20);
            Shake(6, Colors.Black);
            Show(0xDF, 0);
        }
        else
        {
            // On its guard it only takes a scratch. Into an opening the
            // blow has the weapon's whole weight (4, 6, 8), and twice
            // that on the flash.
            uint damage = power_;
            if (phase_ == Open)
            {
                damage = damage + damage;
                if (keen)
                    damage = damage + damage;
                Rest();
            }
            else
            {
                keen = false;           // a hit, no more
            }
            Audio.Fx(keen ? AudioIds.FxCrit : AudioIds.FxSword);
            hp_ = damage >= hp_ ? 0 : hp_ - damage;
            if (hp_ == 0)
            {
                Audio.MonsterDied();
                done_ = true;
                Show(0xC7, 0);          // the embers go; the eyes are left, to fall
            }
            Struck(hp_);
            if (keen && hp_ != 0)
                Crit();
            eyes_ = phase_ != WindUp;   // (claws it is winding up still come)
        }
    }

    // The guardian's turn of the frame.
    static void Guardian()
    {
        clock_ = clock_ - 1;
        if (phase_ == WindUp)
        {
            if (feint_ && clock_ == 15)
                side_ = 3 - side_;      // the other claw after all
            // The eyes narrow and heat up, the claws rise: dim at first,
            // yellow for frames 15-8 (from here on the side is certain),
            // white for the last eight.
            uint heat = clock_ >> 3;
            heat = heat > 3 ? 0u : 3 - heat;
            uint color = C64.GetMemory(eyeRamp_, heat);
            Pair(1, (Colors)color, EyeX, EyeY);
            Claw(color, 0, 46 - (heat << 2));
            if (clock_ == 0)
                Lunge();
        }
        else if (phase_ == Open)
        {
            // reeling: the eyes gutter
            if ((clock_ & 3) == 0)
            {
                if ((clock_ & 4) == 0)
                    Hide();
                else
                    Pair(0, (Colors)C64.GetMemory(eyeRamp_, 0), EyeX, EyeY + 2);
            }
            if (clock_ == 0)
                Rest();
        }
        else if (phase_ == Volley)
        {
            if (clock_ == 0)
            {
                clock_ = 1;
                if (shots_ != 0)
                {
                    Spit();
                    shots_ = shots_ - 1;
                    clock_ = 22 - (skill_ << 1) - skill_;     // 22, 19, 16, 13 frames apart
                }
                else if ((by_[0] | by_[1] | by_[2]) == 0)
                {
                    Rest();                     // the last of them has burnt out
                }
            }
        }
        else if (clock_ == 0)
        {
            // It makes up its mind: embers, or the claws (which, from the
            // third guardian on sometimes from overhead, and the last one
            // sometimes changes sides).
            uint r = C64.Random();
            if ((r & 16) == 0)
            {
                phase_ = Volley;
                shots_ = 3 + (r & 1) + (skill_ >> 1);
                clock_ = 1;
            }
            else
            {
                side_ = (r & 1) + 1;
                feint_ = skill_ == 3 && (r & 8) != 0;
                if (skill_ >= 2 && (r & 6) == 0)
                {
                    side_ = 3;
                    feint_ = false;
                }
                phase_ = WindUp;
                eyes_ = false;
                clock_ = 36 - (skill_ << 2) - skill_;     // 36, 31, 26, 21 frames of warning
                Expand(true);
                Audio.Fx(AudioIds.FxGrowl);
#if SCENE
                dodge_ = (r & 0x60) != 0;
#endif
            }
        }
    }

    // One ember of a volley, from one eye and then the other (the eyes
    // flare as it leaves): from the first guardian drifting a pixel a frame
    // his way (so the middle is not safe either); aimed at
    // the player from the others, the last one's faster; and from the
    // third on every other shot is a pair, one from each eye, that cross
    // under the skull at his height.
    static void Spit()
    {
        eye_ = !eye_;
        uint x = eye_ ? EyeR : EyeL;
        Pair(1, Colors.White, EyeX, EyeY);
        if (skill_ == 0)
        {
            Shot(x, px_ < x ? 255u : 1u, 2);
        }
        else if (skill_ >= 2 && (shots_ & 1) == 0)
        {
            Shot(EyeL, 1, 2);
            Shot(EyeR, 255, 2);
        }
        else
        {
            // across: the distance over the frames it takes to reach his
            // chest (26 at 2 pixels a frame, 18 at 3)
            uint d = px_ - x;
            bool back = d >= 128;
            if (back)
                d = 0 - d;
            d = skill_ == 3 ? d >> 4 : (d >> 5) + (d >> 7);
            if (back)
                d = 0 - d;
            Shot(x, d, skill_ == 3 ? 3u : 2u);
        }
    }

    // A new ember, in the first free place (all three taken: the last one
    // goes and this takes its place).
    static void Shot(uint x, uint dx, uint dy)
    {
        uint i = 0;
        while (i < 2 && by_[i] != 0)
            i = i + 1;
        bx_[i] = x;
        by_[i] = EyeTop;
        bdx_[i] = dx;
        bdy_[i] = dy;
    }

    // Back to watching, for a while it does nothing: shorter for the later
    // guardians, and half as long once it is nearly dead.
    static void Rest()
    {
        phase_ = Watch;
        eyes_ = true;
        uint t = 48 + (C64.Random() & 63) - (skill_ << 3);
        if (hp_ < 11)
            t = t >> 1;
        clock_ = t;
    }

    // Sprites 3 and 4 at double size (the claws) or not (embers, the spark).
    static void Expand(bool on)
    {
        C64.Sprites.Sprite3.ExpandX = on;
        C64.Sprites.Sprite3.ExpandY = on;
        C64.Sprites.Sprite4.ExpandX = on;
        C64.Sprites.Sprite4.ExpandY = on;
    }

    // The claws of the blow side_ (sprites 3-4): from the left or the right,
    // x pixels in from the viewport's edge; from overhead above the skull,
    // and x is how far down they have come.
    static void Claw(uint color, uint x, uint y)
    {
        uint frame = (uint)C64Address.FromLabel("frm_Enc") + Claws;
        if (side_ == 2)
        {
            frame = (uint)C64Address.FromLabel("frm_EncArm") + ClawsMirrored;
            x = 248 - x;
        }
        else if (side_ == 3)
        {
            y = y + (x >> 1);
            x = 136;
        }
        else
        {
            x = 24 + x;
        }
        parts_[26] = frame;
        parts_[27] = color;
        parts_[30] = frame + 1;
        parts_[31] = color;
        C64.Sprites.PlaceGroup(3, 2, x, y, parts_, 24);
        Show(0xE7, 0x18);
    }

    // The claws come down and sweep the floor on their side: most of it,
    // or for a blow from overhead the middle. If the player is out of their
    // way they rake the air and the guardian is left open; if not, they
    // connect.
    static void Lunge()
    {
        bool hit;
        if (side_ == 1)
            hit = px_ < 152;
        else if (side_ == 2)
            hit = px_ > 104;
        else
            hit = px_ - 84 < 88;
        for (uint i = 0; i < 6; i++)
        {
            Claw(hit ? (uint)Colors.White : (uint)Colors.Grey1, i << 4, 50 + i * 20);
            Idle(2);
        }
        Show(0xE7, 0);
        Expand(false);
        if (hit)
        {
            Hurt(8 + skill_ + skill_);
            Rest();
        }
        else
        {
            phase_ = Open;
            clock_ = 72 - (skill_ << 2) - (skill_ << 1);  // 72, 66, 60, 54 frames
        }
    }

    // ---- entrance and exit ----

    // In: kind_, weapon_, and bar_ = the guardian's health.
    static void Enter()
    {
        uint hp = bar_;
        tint_ = C64Address.FromLabel("pal_EncKind") + (ulong)(kind_ << 4);
        eyeRamp_ = C64Address.FromLabel("pal_EncEyes") + (ulong)(kind_ << 2);
        // The player and the embers at their own size (only the claws are
        // doubled, while they are out).
        C64.Sprites.VisibleMask = 0;
        C64.Sprites.ExpandXMask = 0;
        C64.Sprites.ExpandYMask = 0;
        parts_ = new uint[32];
        bx_ = new uint[3];
        by_ = new uint[3];
        bdx_ = new uint[3];
        bdy_ = new uint[3];
        parts_[2] = weapon_ == 0
            ? SpriteStage.Hi + Frame.Spark                  // bare-handed: a glint on the fist
            : (uint)C64Address.FromLabel("frm_EncArm") + weapon_ - 1;
        parts_[6] = SpriteStage.Mc + Frame.Top + 1;         // seen from behind
        parts_[9] = 21;                                     // the legs under the top
        parts_[11] = SpriteStage.Multi | (uint)Colors.Grey1;        // (darker than the bone behind)
        cloak_ = kind_ == 2 ? (uint)Colors.Blue : (uint)Colors.Red;
        parts_[28] = 48;                                    // the claws' right half
        px_ = Middle;
        inv_ = 0;
        hop_ = 0;
        look_ = 0;
        C64.Screen.SetBorderColor(Colors.Black);
        C64.Screen.SetBackgroundColor(Colors.Black);

        // The room closes like a pair of jaws, top and bottom rows first.
        for (uint i = 0; i < 11; i++)
        {
            C64.Screen.WaitForVBlank();
            C64.Screen.SetCellColors(0, i, 40, 1, 0, Colors.Black);
            C64.Screen.SetCellColors(0, 20 - i, 40, 1, 0, Colors.Black);
        }

        // Two eyes burn in the dark while the picture goes up unseen (every
        // cell is black on black).
        C64.Screen.DrawImage(0, 0, C64Address.FromLabel("img_EncPixels"));
        Pair(1, (Colors)C64.GetMemory(eyeRamp_, 0), EyeX, EyeY);
        C64.Screen.MirrorCells(0, 0, 40, 21);
        bar_ = MaxHp;
        Bar(hp);
        Idle(2);
        // A shape looms out of the dark...
        C64.Screen.SetCellColors(4, 0, 32, 18, 0xB6, Colors.Blue);
        Idle(30);
        // ...and the torches catch: the colours sweep in, left half then
        // right (no screen blank: the HUD panel below must not blink).
        C64.Screen.DrawImage(0, 0, C64Address.FromLabel("img_EncColours"));
        C64.Screen.RemapCellColors(4, 0, 16, 18, tint_);
        C64.Screen.MirrorCellColors(0, 0, 40, 21);
        // this guardian's name and its own marks (a broken horn, a third
        // eye weeping blood), drawn over both halves
        ulong marks = C64Address.FromLabel("img_EncKind0");
        if (kind_ == 1)
            marks = C64Address.FromLabel("img_EncKind1");
        if (kind_ == 2)
            marks = C64Address.FromLabel("img_EncKind2");
        if (kind_ == 3)
            marks = C64Address.FromLabel("img_EncKind3");
        C64.Screen.DrawImage(0, 0, marks);
        eyes_ = true;
        // the player steps in below it
        charge_ = 0;
        Player(0);
        Show(0xFF, 7);
    }

    // The dark closes over it again.
    static void Leave()
    {
        eyes_ = false;
        Hide();
        C64.Sprites.VisibleMask = 0;
        C64.Sprites.ExpandXMask = 0;
        C64.Sprites.ExpandYMask = 0;
        C64.Screen.SetCellColors(0, 0, 40, 21, 0, Colors.Black);
    }

    // ---- idle life ----

    // Lets `frames` frames pass with the picture alive: the flames shift;
    // the eyes (while the sprites are eyes) pulse and blink.
    static void Idle(uint frames)
    {
        for (uint i = 0; i < frames; i++)
        {
            C64.Screen.WaitForVBlank();
            tick_ = tick_ + 1;
            Hud.Tick();
            if (look_ != 0)
                look_ = look_ - 1;
            if ((C64.Random() & 3) == 0 && bar_ != 0)       // (still while it dies)
            {
                C64.Screen.RemapCellColors(1, 3, 2, 2, C64Address.FromLabel("pal_EncTorch"));
                C64.Screen.RemapCellColors(37, 3, 2, 2, C64Address.FromLabel("pal_EncTorch"));
            }
            if (eyes_ && (tick_ & 7) == 0)
            {
                // mid, hot, white-hot, hot: the fire breathes
                uint step = (tick_ >> 3) & 3;
                if (look_ != 0)
                    Pair(1, (Colors)C64.GetMemory(eyeRamp_, 2), EyeX + lookX_, EyeY + 1);
                else
                    Pair(0, (Colors)C64.GetMemory(eyeRamp_, step == 0 ? 1u : step == 3 ? 2u : step), EyeX, EyeY);
                if (tick_ > 247)                       // a blink, every five seconds
                    Hide();
            }
        }
    }

    static void Hide()
    {
        C64.Sprites.Sprite6.Visible = false;
        C64.Sprites.Sprite7.Visible = false;
    }

    // Shows a frame on sprites 6 and 7, sprite 6 at (x, y). Frames 0-1 are
    // the eyes: the same frame twice, at the sockets. CritText: sprite 7
    // shows it again in black, 2 pixels down and right, as its shadow (it is
    // behind sprite 6). The others are two halves side by side, at double
    // size.
    static void Pair(uint frame, Colors color, uint x, uint y)
    {
        uint sheet = (uint)C64Address.FromLabel("frm_Enc");
        bool big = frame > 1;
        Sprite s = C64.Sprites.Sprite6;
        s.Frame = sheet + frame;
        s.X = x;
        s.Y = y;
        s.Color = color;
        s.ExpandX = big;
        s.ExpandY = big;
        s.Visible = true;
        s = C64.Sprites.Sprite7;
        if (frame == CritText)
        {
            x = x + 2;
            y = y + 2;
            color = Colors.Black;
        }
        else
        {
            x = x + (big ? 48u : EyeGap);
            if (big)
                frame = frame + 1;
        }
        s.Frame = sheet + frame;
        s.X = x;
        s.Y = y;
        s.Color = color;
        s.ExpandX = big;
        s.ExpandY = big;
        s.Visible = true;
    }

    // ---- the readout ----

    // Drains the health bar down to hp, a point per frame once the
    // picture is showing.
    static void Bar(uint hp)
    {
        while (bar_ != hp)
        {
            bar_ = bar_ - 1;
            uint x = 100 + bar_ * 4;
            C64.Screen.DrawRectangle(x, 156, x + 3, 163, true, false, BitmapColorSource.Background);
            if (eyes_)
                Idle(1);
        }
    }

    // ---- blows ----

    // Shakes the picture for `frames` frames, dying away; the dark flashes
    // `flash` for the first three, and on a white flash (a blow landing)
    // the face flashes light-for-dark for two.
    static void Shake(uint frames, Colors flash)
    {
        for (uint i = 0; i < frames; i++)
        {
            C64.Screen.WaitForVBlank();
            if (i < 2 && flash == Colors.White)
                C64.Screen.RemapCellColors(12, 5, 16, 7, C64Address.FromLabel("pal_EncFlash"));
            C64.Screen.SetBackgroundColor(i < 3 ? flash : Colors.Black);
            C64.Screen.SetScrollX((i & 1) == 0 ? (frames - i) >> 1 : 0u);
            Idle(1);
        }
        C64.Screen.SetScrollX(0);
        C64.Screen.SetBackgroundColor(Colors.Black);
    }

    // A critical hit: "CRIT!", with a drop shadow, rises up over the
    // guardian's head into the dark.
    static void Crit()
    {
        for (uint i = 0; i < 24; i++)
        {
            Pair(CritText, (i & 4) == 0 ? Colors.White : Colors.Yellow, 160, 70 - i);
            Idle(1);
        }
        // ...and it sees stars: three circle its head (sprites 3-5, free
        // in an opening, at double size), its eyes rolling.
        C64.Sprites.ExpandXMask = 0x38;
        C64.Sprites.ExpandYMask = 0x38;
        for (uint i = 0; i < 64; i++)
        {
            for (uint n = 0; n < 3; n++)
            {
                uint o = 12 + (n << 2);
                uint k = (i + n * 5 + n) & 15;
                parts_[o + 2] = SpriteStage.Hi + Frame.Spark;
                parts_[o + 3] = ((i + n) & 4) == 0 ? (uint)Colors.White : (uint)Colors.Yellow;
                C64.Sprites.PlaceGroup(3 + n, 1, StarX[k], StarY[k], parts_, o);
            }
            Show(0xC7, 0x38);
            if ((i & 3) == 0)
                Pair(0, (Colors)C64.GetMemory(eyeRamp_, 1), EyeX + ((i & 8) == 0 ? 2u : 254u), EyeY + ((i & 4) == 0 ? 0u : 2u));
            Idle(1);
        }
        Show(0xC7, 0);
        C64.Sprites.ExpandXMask = 0;
        C64.Sprites.ExpandYMask = 0;
    }

    // The stars' way round the skull: an ellipse, 16 points.
    static readonly uint[] StarX = { 204, 201, 191, 177, 160, 143, 129, 119, 116, 119, 129, 143, 160, 177, 191, 201 };
    static readonly uint[] StarY = { 56, 59, 62, 64, 65, 64, 62, 59, 56, 53, 50, 48, 47, 48, 50, 53 };

    // The player's blade lands: stroke, flash, recoil, the bar drains; at
    // no health left the guardian dies.
    static void Struck(uint hp)
    {
        eyes_ = false;
        Pair(Stroke, Colors.Yellow, 148, 92);
        Idle(1);
        Pair(Stroke, Colors.White, 136, 104);
        Shake(10, Colors.White);
        Pair(Stroke, Colors.Grey2, 124, 116);
        Idle(2);
        Pair(1, (Colors)C64.GetMemory(eyeRamp_, 0), EyeX, EyeY);
        Bar(hp);
        if (hp == 0)
        {
            // Its eyes fall out of its head like embers, and it sinks back
            // into the dark.
            for (uint i = 0; i < 40; i++)
            {
                Pair(0, (Colors)C64.GetMemory(eyeRamp_, i < 20 ? 1u : 0u), EyeX, EyeY + i * 2);
                Idle(1);
            }
            Hide();
            for (uint i = 0; i < 5; i++)
            {
                C64.Screen.RemapCellColors(0, 0, 40, 21, C64Address.FromLabel("pal_EncFade"));
                Idle(8);
            }
        }
    }

#if SCENE_ENCOUNTER
    // Scene builds (tools/catacombs-shot.ps1 -Scene ENC, ENC1, ENC2, ENC3:
    // the four guardians): duel after duel, fought by Input's own player.
    // ENCLOSE: against the first guardian by a player who stands in the
    // middle and never strikes, and dies. Never returns.
    public static void Scene()
    {
#if SCENE_ENC1
        kind_ = 1;
#elif SCENE_ENC2
        kind_ = 2;
#elif SCENE_ENC3
        kind_ = 3;
#else
        kind_ = 0;
#endif
        skill_ = kind_;
        for (;;)
        {
            hp_ = MaxHp;
            bar_ = MaxHp;
            player_ = 100;
            Hud.SetHealth(100);
            weapon_ = kind_ == 3 ? 1u : kind_;     // fist, sword, axe, sword
            power_ = 2 + weapon_;
            Enter();
            Duel();
            Leave();
        }
    }
#endif
}
