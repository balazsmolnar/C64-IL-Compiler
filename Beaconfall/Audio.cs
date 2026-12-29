using C64Lib;

[assembly: RawAssembly(Order = 30, Resource = "music.asm")]

namespace Beaconfall;

// The score and the effects are written in audio/score.py. The tune of the
// night grows as the beacons are lit.
static class Audio
{
    static uint layer_ = 255;           // none yet

    public static void Song(uint song)
    {
        layer_ = 255;
        C64.Music.Play(song);
    }

    public static void Play(uint effect) => C64.Music.PlayEffect(effect);

    public static void Layer(uint burning)
    {
        uint layer = burning < 2 ? 0u : burning < 4 ? 1u : 2u;
        if (layer == layer_)
            return;
        layer_ = layer;
        C64.Music.Play(AudioIds.SongNight + layer);
    }
}
