using C64Lib;
namespace Hunchback;

class Player
{

    private ulong x_;
    private uint y_;
    private int frameCounter_;
    private int jumpFrameCounter_;
    private bool left_;
    private bool jump_;
    private bool jumpFromRope_;
    private bool onBell_;
    public bool Dead;
    public bool OnRope;
    public Rope Rope;
    public bool Complete;
    private Wall wall_;

    // On a level that ends at Esmerelda's tower: its stones are background
    // like any other, but touching them is not death (the original stops
    // testing the background 24 pixels before the tower's first column).
    public bool IsEsmereldaLevel;

    public ulong X
    {
        get => x_;
        set
        {
            x_ = value;
            sprite_.X = value;
        }
    }
    public uint Y
    {
        get => y_;
        set
        {
            y_ = value;
            sprite_.Y = value;
        }
    }
    private Sprite sprite_;

    public Sprite Sprite
    {
        set => sprite_ = value;
    }

    public void Init(Wall wall)
    {
        sprite_.DataBlock = C64Address.FromLabel("spt_player_right_0");
        sprite_.MultiColor = true;
        sprite_.Visible = true;
        sprite_.Color = Colors.Green;
        var tmp = sprite_.IsInCollision;
        tmp = sprite_.IsInBackgroundCollision;
        jump_ = false;
        Dead = false;
        wall_ = wall;
        Y = 117;
        X = 40;

    }

    public void Move()
    {
        var backgroundCollision = sprite_.IsInBackgroundCollision;
        var onBellWall = wall_.IsRowOfBells;

        if (backgroundCollision)
        {
            // Reaching the exit-door decoration is detected via background
            // collision too (BuildBasicWall draws it for every wall type,
            // including RowOfBells), so this has to run regardless of wall
            // type -- only the *death* half of this check is RowOfBells-
            // specific.
            if (X > 300)
            {
                LevelComplete();
                return;
            }
            // Row-of-bells levels never reach the normal "any other
            // background collision is death" rule -- Restructure/Quasi.asm's
            // Quasi_CheckCollision dispatches LEVEL_ROWOFBELLS straight to
            // its own pit-fall check (further below), never falling through
            // to the default SPRCBG-is-death path other wall types use.
            // Ordinary levels are unaffected by this -- it only changes what
            // background collision means specifically for RowOfBells walls.
            // Same kind of exception onBellWall already is, scoped to
            // exactly the tower's own column span so it doesn't weaken
            // normal wall-collision death anywhere else on the level (see
            // IsEsmereldaLevel's own comment above -- X>=240 is the
            // corrected, column-formula-derived threshold).
            bool nearTower = IsEsmereldaLevel && X >= 240UL;
            if (!onBellWall && !nearTower)
            {
                Die();
                return;
            }
        }

        if (OnRope)
        {
            jump_ = false;
            X = Rope.PlayerX;
            Y = 116u;
        }

        if (!jump_ && IsJump)
        {
            C64.Sound.PlayEffectReg1(WaveForm.Rectangle, 1024UL, 0x4028UL, 0, 9, true);
            if (OnRope)
            {
                jumpFromRope_ = true;
                OnRope = false;
            }
            onBell_ = false;
            jump_ = true;
            jumpFrameCounter_ = 0;
        }

        if (jump_)
        {
            Y = 117u - (uint)JumpOffsets[jumpFrameCounter_];
            jumpFrameCounter_++;
            if (jumpFrameCounter_ == 16)
            {
                jump_ = false;
                jumpFromRope_ = false;
            }
        }

        if (IsLeft)
        {
            left_ = true;
            if (!OnRope)
            {
                X -= 2;
                frameCounter_++;
            }
        }
        if (IsRight)
        {
            left_ = false;
            if (!OnRope)
            {
                X += 2;
                frameCounter_++;
            }
        }
        if (frameCounter_ == 4)
            frameCounter_ = 0;

        // The row of bells, as the original plays it (Quasi.asm's
        // Quasi_RowOfBellsCollisionCheck and Quasi_CheckCollision's
        // .CheckBellPitFall). Touching a bell rope while not jumping grabs
        // it: he hangs at that rope's own position, whatever the stick
        // says, and its bell rings. A jump lets go, and carries him 32
        // pixels -- exactly one rope on -- if the stick is held all the
        // way. Between the ropes there is nothing to stand on: not
        // jumping, not hanging and not within reach of a rope (the 11
        // pixels to its right, where a jump from the last rope comes
        // down), he falls.
        if (onBellWall)
        {
            if (backgroundCollision && !jump_ && wall_.IsBellZone(x_))
            {
                if (!onBell_)
                {
                    onBell_ = true;
                    wall_.PlayBellSound(x_);
                }
                X = wall_.GetBellSnapX(x_);
            }
            else
            {
                onBell_ = false;
            }
            if (!jump_ && !onBell_ && wall_.IsBellPit(x_))
            {
                Die();
                return;
            }
        }

        if (Y == 117 && !jumpFromRope_ && wall_.IsHole(x_))
        {
            Die();
        }
        SetFrame();

    }

    public void SetOnRope(Rope rope)
    {
        if (jumpFromRope_)
            return;
        Rope = rope;
        OnRope = true;
    }
    public void Die()
    {
        // He cries out, then falls (Quasi_Dying).
        Sfx.Dying();
        while (Y < 244)
        {
            Y += 6;
            C64.Delay(1);
        }
        Dead = true;
        sprite_.Visible = false;
    }

    // Each direction has eight frames in a row from spt_player_right_0 and
    // spt_player_left_0 (the sheet's order, SpriteImport.cs): walking 0-3,
    // jumping 4-6 and hanging 7. The walk shows them as 0, 3, 1, 2. The
    // intro's hunchback uses them too.
    private static readonly uint[] WalkFrames = { 0, 3, 1, 2 };
    private const uint HangingFrame = 7;

    public static ulong FrameAddress(bool left, uint frame) =>
        (left ? C64Address.FromLabel("spt_player_left_0") : C64Address.FromLabel("spt_player_right_0")) + frame * 64UL;

    // The frame for a step of the walk (any number: it repeats every four)
    // and for one of the jump's 16 steps.
    public static uint WalkFrame(uint step) => WalkFrames[step & 3];
    public static uint JumpFrame(uint step) => step < 6 ? 4u : step < 10 ? 5u : 6u;

    private void SetFrame()
    {
        uint frame;
        // No art of its own for hanging from a bell: the rope one is close
        // enough (both grip something overhead with both arms).
        if (OnRope || onBell_)
            frame = HangingFrame;
        else if (jump_)
            frame = JumpFrame((uint)jumpFrameCounter_);
        else
            frame = WalkFrame((uint)frameCounter_);
        sprite_.DataBlock = FrameAddress(left_, frame);
    }

    private void LevelComplete()
    {
        Complete = true;
    }

    // Forgets what the sprite has touched so far. The VIC remembers every
    // collision until it is asked: the wall that scrolled in through him,
    // the "GET READY" text over a bell rope.
    public void ClearCollisions()
    {
        var touched = sprite_.IsInCollision;
        touched = sprite_.IsInBackgroundCollision;
    }

    // A step to the left with nothing else going on: back to the start of
    // the next wall while it scrolls in. He keeps facing the way he is
    // going to go, as in the original.
    public void WalkLeft()
    {
        left_ = false;
        X -= 2;
        frameCounter_++;
        if (frameCounter_ == 4)
            frameCounter_ = 0;
        SetFrame();
    }

    // How high he is in each of the jump's 16 steps.
    private static readonly int[] JumpOffsets = { 0, 6, 11, 14, 16, 18, 19, 20, 20, 19, 18, 16, 14, 11, 6, 0 };

#if SCENE
    // Scene builds play by themselves (see Game.cs): always to the right,
    // jumping where the level needs it.
    private bool IsLeft => false;

    private bool IsRight => true;

    private bool IsJump => OnRope || onBell_ || wall_.IsJumpPoint(x_);
#else
    private bool IsLeft => Input.Left;

    private bool IsRight => Input.Right;

    private bool IsJump => Input.Fire;
#endif
}