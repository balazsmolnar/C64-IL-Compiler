"""Beaconfall's music and sound effects.

Run this file to regenerate music.asm (the data the game embeds) and
AudioIds.cs (song and effect numbers):

    python Beaconfall/audio/score.py

The notation is explained at the top of tools/sidmusic.py; the player is
asm/C64Music.asm. Rows are sixteenth notes, bars 16 rows, a tick is one PAL
frame.

Voice 1: bass and drums (each drum is the attack of a bass note). Voice 2:
the tune. Voice 3: chords -- and the voice the effects borrow.

Everything is in D minor over Dm Bb F C. The night has three versions of one
tune, by the beacons lit (Audio.Layer): a drone and a far bell; then a pulse
under it; then the whole band.
"""

import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', '..', 'tools'))
from sidmusic import Score, note_number  # noqa: E402

PULSE, SAW, TRI, NOISE = 0x41, 0x21, 0x11, 0x81


NAMES = ['c-', 'c#', 'd-', 'd#', 'e-', 'f-', 'f#', 'g-', 'g#', 'a-', 'a#', 'b-']


def phrase(s, name, text, chords):
    """A pattern of one bar's text once per chord, transposed. chords:
    (semitones, quality) pairs; a '%' in the text is the quality."""
    def move(m, trans):
        n = note_number(m.group(0)) + trans
        return NAMES[n % 12] + str(n // 12)
    s.pattern(name, ' | '.join(
        re.sub(r'(?<![@\w])[a-g][-#b]\d', lambda m: move(m, trans), text.replace('%', quality))
        for trans, quality in chords))


def build():
    s = Score(sfx_voice=2, max_rows=28)

    # ---- instruments ------------------------------------------------------
    s.instrument('drone', ad=0x69, sr=0x6A, wave=[(PULSE, 0)], pw=0x380, pws=0x0C, legato=True, filt=0x18, fdel=1)
    s.instrument('bass', ad=0x08, sr=0x86, wave=[(SAW, 12), (PULSE, 0)], pw=0x400, pws=0x38, filt=0x60, fdel=-6)
    s.instrument('kick', ad=0x08, sr=0x98, pw=0x400, pws=0x40, filt=0x70, fdel=-7,
                 wave=[(NOISE, 'a-5'), (PULSE, 'e-3'), (0, 'a-2'), (PULSE, 0)])
    s.instrument('snare', ad=0x08, sr=0x98, pw=0x400, pws=0x40,
                 wave=[(NOISE, 'd-6'), (PULSE, 'a-3'), (NOISE, 'a-5'), (0, 'f-5'), (PULSE, 0)])
    s.instrument('bell', ad=0x0B, sr=0x0B, wave=[(PULSE, 12), (TRI, 12), (0, 0)], pw=0x200)
    s.instrument('lead', ad=0x28, sr=0xA9, wave=[(PULSE, 0)], pw=0x700, pws=0x24, vib=(5, 14))
    s.instrument('horn', ad=0x38, sr=0xC9, wave=[(SAW, 0)], vib=(5, 16), filt='keep')
    for q, (third, top) in dict(m=(3, 7), M=(4, 7)).items():
        s.instrument('pad' + q, ad=0x4A, sr=0x6B, pw=0x500, pws=0x1C, filt='keep', gate=18,
                     wave=[(PULSE, 0), (0, top), (0, third), ('jump', 0)])
        s.instrument('arp' + q, ad=0x08, sr=0xA8, pw=0x500, pws=0x40,
                     wave=[(PULSE, 0), (0, third), (0, top), (0, 12), ('jump', 0)])

    turn = [(0, 'm'), (-4, 'M'), (3, 'M'), (-2, 'M')]           # Dm Bb F C
    turn2 = [(0, 'm'), (-4, 'M'), (-2, 'M'), (-5, 'M')]         # Dm Bb C A

    # ---- chords and basses ----------------------------------------------------
    texts = {
        'pads': '@pad% d-3:16',
        'arps': '@arp% d-4:2 d-4:2 d-4:1 d-4:1 d-4:2 d-4:2 d-4:2 d-4:1 d-4:1 d-4:2',
        'stabs': '@arp% d-4:3 d-4:3 d-4:2 d-4:3 d-4:3 d-4:2',
        'drones': '@drone d-2:16',
        'pulse': '@bass d-2:4 d-2:2 d-3:2 d-2:4 d-2:2 a-2:2',
        'drive': '@kick d-2:2 @bass d-2:2 d-3:1 d-2:1 @snare d-2:2 @kick d-2:1 @bass d-2:1 d-3:2'
                 ' @snare d-2:2 @bass d-3:1 d-2:1',
        'gallop': '@kick d-2:2 @bass d-2:1 d-2:1 @snare d-2:2 @bass d-3:2 @kick d-2:2 @kick d-2:2'
                  ' @snare d-2:2 @bass d-3:1 d-2:1',
    }
    for name, text in texts.items():
        phrase(s, name + '1', text, turn)
        phrase(s, name + '2', text, turn2)
    phrase(s, 'dawnBass', texts['gallop'], [(0, 'M'), (5, 'M'), (-5, 'M'), (0, 'M')])
    phrase(s, 'dawnStabs', texts['stabs'], [(0, 'M'), (5, 'M'), (-5, 'M'), (0, 'M')])
    phrase(s, 'darkBass', texts['drones'], [(0, 'm'), (-4, 'M'), (0, 'm'), (-7, 'm')])
    phrase(s, 'darkPads', texts['pads'], [(0, 'm'), (-4, 'M'), (0, 'm'), (-12, 'm')])

    # ---- tunes ------------------------------------------------------------------
    s.pattern('bell1', '@bell d-5:6 a-4:10 | r:16 | c-5:6 f-5:10 | r:16')
    s.pattern('bell2', '@bell a-5:6 f-5:10 | r:16 | g-5:4 f-5:4 e-5:8 | c#5:16')
    s.pattern('far1', '@lead a-4:12 d-5:4 | f-5:12 e-5:4 | c-5:12 a-4:4 | g-4:16')
    s.pattern('far2', '@lead a-4:12 d-5:4 | f-5:8 a-5:8 | g-5:8 e-5:8 | c#5:4 e-5:4 a-5:8')
    s.pattern('hero1', '@horn d-4:3 a-4:3 d-5:6 e-5:2 f-5:2 | f-5:3 e-5:3 d-5:6 a#4:4 |'
                       ' c-5:3 a-4:3 f-5:6 g-5:2 a-5:2 | g-5:6 e-5:2 c-5:8')
    s.pattern('hero2', '@horn d-4:3 a-4:3 d-5:6 e-5:2 f-5:2 | a#5:3 a-5:3 f-5:6 d-5:4 |'
                       ' g-5:3 f-5:3 e-5:4 c-5:2 d-5:2 e-5:2 | c#5:4 e-5:4 a-5:8')
    s.pattern('hero3', '@lead l2 f-5 e-5 d-5 a-4 d-5 e-5 f-5 a-5 | a#5:6 a-5:2 f-5:8 |'
                       ' a-5 g-5 f-5 c-5 f-5 g-5 a-5 c-6 | g-5:12 e-5:4')

    # ---- songs --------------------------------------------------------------------
    low = dict(res=10, mode='lp', cut=(0x10, 0x60))
    bright = dict(res=11, mode='lp', cut=(0x18, 0x78))
    s.song('title', tempo=7, end='loop', volume=15, filter=bright,
           voices=[['drones1', 'pulse2', 'drive1', 'drive2'],
                   ['bell1', 'far2', 'hero1', 'hero2'],
                   ['pads1', 'pads2', 'arps1', 'stabs2']])
    s.song('night', tempo=8, end='loop', volume=15, filter=low,
           voices=[['drones1', 'drones2'], ['bell1', 'bell2'], ['pads1', 'pads2']])
    s.song('night_b', tempo=7, end='loop', volume=15, filter=bright,
           voices=[['pulse1', 'pulse2'], ['far1', 'far2'], ['arps1', 'arps2']])
    s.song('night_c', tempo=6, end='loop', volume=15, filter=bright,
           voices=[['drive1', 'gallop2'] * 2,
                   ['hero1', 'hero2', 'hero3', 'hero2'],
                   ['stabs1', 'arps2'] * 2])
    s.pattern('dawnLead', '@horn d-4:3 f#4:3 a-4:2 d-5:8 | d-5:3 e-5:3 f#5:2 g-5:8 |'
                          ' a-5:6 g-5:2 f#5:4 e-5:4 | d-5:12 r:4')
    s.song('dawn', tempo=6, end='loop', volume=15, filter=bright,
           voices=[['dawnBass'], ['dawnLead'], ['dawnStabs']])
    s.pattern('darkLead', '@lead l4 a-4 g#4 g-4 f#4 | f-4 e-4 d-4 c#4 | d-4:16 | r:16')
    s.song('dark', tempo=8, end='stop', volume=15, filter=low,
           voices=[['darkBass'], ['darkLead'], ['darkPads']])

    # ---- effects: later ones win over earlier ones --------------------------------
    s.instrument('fx_shot', ad=0x06, sr=0x04, pw=0x400, slide=-900, gate=3, wave=[(SAW, 'c-7'), (PULSE, 'c-7')])
    s.effect('shot', 'fx_shot', 'c-7', 9)
    s.instrument('fx_thunder', ad=0x2B, sr=0x0B, slide=-6, gate=50, wspd=3,
                 wave=[(NOISE, 'c-4'), (0, 'g-3'), (0, 'd-4'), (0, 'e-3'), (0, 'c-3')])
    s.effect('thunder', 'fx_thunder', 'c-3', 70)
    s.instrument('fx_hit', ad=0x05, sr=0x04, gate=3, wave=[(NOISE, 'c-6'), (PULSE, 'a-5'), (0, 'd-6')], pw=0x800)
    s.effect('hit', 'fx_hit', 'c-5', 8)
    s.instrument('fx_blast', ad=0x0A, sr=0x09, slide=-40, gate=12, wspd=2,
                 wave=[(NOISE, 'c-6'), (0, 'g-4'), (0, 'c-5'), (0, 'e-4'), (0, 'c-4')])
    s.effect('blast', 'fx_blast', 'c-4', 32)
    s.instrument('fx_boost', ad=0x48, sr=0xA9, pw=0x300, pws=0x50, slide=90, gate=14, wave=[(SAW, 'd-3'), (PULSE, 'd-3')])
    s.effect('boost', 'fx_boost', 'd-3', 50)
    s.instrument('fx_pickup', ad=0x09, sr=0x07, wspd=3, pw=0x800, pws=0x60, gate=12,
                 wave=[(PULSE, 'd-5'), (0, 'a-5'), (0, 'd-6'), (0, 'a-6')])
    s.effect('pickup', 'fx_pickup', 'd-5', 30)
    s.instrument('fx_alarm', ad=0x08, sr=0xA6, pw=0x800, wspd=6, gate=6, wave=[(PULSE, 'a-5'), (0, 'e-5'), ('jump', 0)])
    s.effect('alarm', 'fx_alarm', 'a-5', 46)
    s.instrument('fx_dark', ad=0x09, sr=0xC9, pw=0x400, pws=0x40, slide=-24, gate=16, wave=[(SAW, 'd-4')])
    s.effect('dark', 'fx_dark', 'd-4', 56)
    s.instrument('fx_crash', ad=0x08, sr=0xC8, slide=-60, gate=10, wspd=2,
                 wave=[(NOISE, 'a-4'), (PULSE, 'a-2'), (NOISE, 'd-4'), (PULSE, 'd-2'), (NOISE, 'a-3')], pw=0x800)
    s.effect('crash', 'fx_crash', 'a-3', 26)
    s.instrument('fx_beacon', ad=0x09, sr=0xAA, wspd=4, pw=0x400, pws=0x70, gate=24,
                 wave=[(PULSE, 'd-4'), (0, 'f#4'), (0, 'a-4'), (0, 'd-5'), (0, 'f#5'), (0, 'a-5'), (0, 'd-6'), (0, 'a-5'),
                       (0, 'd-6')])
    s.effect('beacon', 'fx_beacon', 'd-4', 70)
    return s


if __name__ == '__main__':
    score = build()
    score.write_asm(os.path.join(HERE, 'music.asm'), 'Beaconfall/audio/score.py')
    score.write_cs(os.path.join(HERE, 'AudioIds.cs'), 'Beaconfall', 'AudioIds', 'Beaconfall/audio/score.py')
    print('music data: %d bytes' % score.data_size())
    for song in score.songs:
        print('  %-8s %3d rows, tempo %d: %.1f s' % (song['name'], song['rows'], song['tempo'], song['rows'] * song['tempo'] / 50.12))
