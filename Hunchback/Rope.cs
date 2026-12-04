using C64Lib;
namespace Hunchback;

class Rope : GameObject
{

    private uint frameCounter_;
    private uint counter_;

    private Sprite sprite1_;
    private Sprite sprite2_;

    public uint PlayerX;

    public Sprite Sprite1
    {
        set => sprite1_ = value;
    }

    public Sprite Sprite2
    {
        set => sprite2_ = value;
    }

    public override void Init()
    {
        sprite1_.Color = Colors.White;
        sprite2_.Color = Colors.White;
        sprite1_.ExpandX = sprite1_.ExpandY = true;
        sprite2_.ExpandX = sprite2_.ExpandY = true;
        sprite1_.X = 0xB8;
        sprite2_.X = 0xC0;
        sprite1_.Y = 66;
        sprite2_.Y = 108;
        // Screen.Clear() at the top of every level wipes the sprite data
        // pointers (they live in the last 8 bytes of screen RAM), so the
        // DataBlock must be set before Visible -- otherwise these sprites
        // are visible for a frame pointing at whatever blank/stale value
        // Screen.Clear() left there (see the same fix in Enemy.Init()).
        sprite1_.DataBlock = C64Address.FromLabel("spt_rope_14");
        sprite2_.DataBlock = C64Address.FromLabel("spt_rope_15");
        sprite1_.Visible = true;
        sprite2_.Visible = true;
        frameCounter_ = 0;
    }

    public override void Move()
    {
        counter_++;
        if (counter_ < 6)
            return;
        counter_ = 0;

        if (frameCounter_ == 0 || frameCounter_ == 16)
            C64.Sound.PlayEffectReg2(WaveForm.Noise, 0x0F64UL, 0UL, 176, 0, false);
        frameCounter_++;
        if (frameCounter_ == 32)
            frameCounter_ = 0;
        SetFrame();
    }

    // The original's tbl_RopeLowerX and tbl_QuasiRopeXPosition, by frame.
    private static readonly ulong[] LowerX =
        { 0xC0, 0xBA, 0xB8, 0xB8, 0xB8, 0xB8, 0xB8, 0xB8, 0x8A, 0x8A, 0x8A, 0x8A, 0x8A, 0x8A, 0x88, 0x82 };
    private static readonly uint[] HangingX =
        { 0xC6, 0xC2, 0xBA, 0xB2, 0xAC, 0xA6, 0x9E, 0x98, 0x94, 0x8A, 0x82, 0x7C, 0x76, 0x6E, 0x66, 0x62 };

    // Frames 0-7 swing right (sprite pairs 14/15 down to 0/1), 8-15 left
    // (16/17 up to 30/31); the sprites are consecutive from spt_rope_0. Over
    // 32 steps the rope swings out and back: 0..15, then 15..0.
    private void SetFrame()
    {
        uint frame = frameCounter_ >= 16 ? 31 - frameCounter_ : frameCounter_;
        bool right = frame < 8;
        ulong upper = C64Address.FromLabel("spt_rope_0") + (right ? 14 - 2 * frame : 2 * frame) * 64UL;
        sprite1_.DataBlock = upper;
        sprite2_.DataBlock = upper + 64;
        sprite1_.X = right ? 0xB8UL : 0x8AUL;
        sprite2_.X = LowerX[frame];
        PlayerX = HangingX[frame] + 20;
    }
}