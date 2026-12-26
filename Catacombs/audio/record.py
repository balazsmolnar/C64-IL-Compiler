"""Build Catacombs audio scenes and record them in VICE.

    python Catacombs/audio/record.py                 # every scene
    python Catacombs/audio/record.py EXPLORE COMBAT  # just these
    python Catacombs/audio/record.py --sid 6581      # the older SID model

For each scene this builds the game with SCENE_AUDIO_<name> defined (it
then boots straight into that music/effect and stays there -- see
Audio.Init), and writes into .debug-tmp/audio/:

    <scene>.prg          the scene build itself (run it in VICE to listen)
    <scene>.dump.txt     every SID register write, cycle-timed
    <scene>-<sid>.wav    the audio, 48 kHz mono, recorded in real time

Scenes are built one after another (they share the build output folder)
and then recorded all at once, each in its own VICE. The normal game is
rebuilt at the end, so prg/catacombs.prg is the real game again.
Then run analyze.py on the results.
"""

import argparse
import os
import shutil
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import vice_record  # noqa: E402

# scene -> emulated seconds to record (from power-on; the program starts ~3 s in)
SCENES = {
    'EXPLORE': 112,   # the 92 s tune and the start of its second time round
    'COMBAT': 48,     # 20 s loop, twice
    'TITLE': 60,      # 27 s, the last 23 of them a loop
    'SNEAK': 44,      # 36 s loop
    'DEATH': 20,
    'VICTORY': 22,    # 5 s of exploration, the fanfare breaking in, exploration resuming
    'RESUME': 30,     # 10 s of exploration, 5 s of combat, exploration resumed where it was
    'SFX': 38,        # every effect in turn, 2 s apart, no music
    'SFXMIX': 38,     # the same over the exploration tune
    'SFXCOMBAT': 38,  # the same over the combat tune
    'SFXGATED': 38,   # the same while voice 3 holds a chord (gate on)
}


def run(args, **kw):
    r = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, **kw)
    if r.returncode != 0:
        sys.exit('FAILED: %s\n%s' % (' '.join(args), r.stdout))
    return r.stdout


def build(scene):
    """Builds the game (scene '' = the real game) to prg/catacombs.prg."""
    run(['dotnet', 'build', os.path.join(ROOT, 'Catacombs', 'Catacombs.csproj'), '-nologo', '-v', 'q',
         '-p:Scene=' + (('AUDIO_' + scene) if scene else '')])
    for d in ('asm/catacombs', 'prg'):
        os.makedirs(os.path.join(ROOT, d), exist_ok=True)
    prg = os.path.join(ROOT, 'prg', 'catacombs.prg')
    out = run(['cmd', '/c', os.path.join(ROOT, 'Catacombs', 'measure.bat')])
    if not os.path.exists(prg):
        sys.exit('FAILED: no prg\n' + out)
    return prg


if __name__ == '__main__':
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('scenes', nargs='*', help='default: all of ' + ' '.join(SCENES))
    ap.add_argument('--sid', choices=['6581', '8580'], default='8580')
    ap.add_argument('--out', default=os.path.join(ROOT, '.debug-tmp', 'audio'))
    ap.add_argument('--no-wav', action='store_true', help='register dumps only (seconds, not minutes)')
    a = ap.parse_args()
    scenes = [s.upper() for s in a.scenes] or list(SCENES)
    for s in scenes:
        if s not in SCENES:
            sys.exit('unknown scene %s (have: %s)' % (s, ' '.join(SCENES)))
    os.makedirs(a.out, exist_ok=True)

    run(['dotnet', 'build', os.path.join(ROOT, 'Compiler', 'Compiler.csproj'), '-nologo', '-v', 'q'])
    for s in scenes:
        shutil.copyfile(build(s), os.path.join(a.out, s + '.prg'))
        print('built', s, flush=True)
    build('')

    def dump(s):
        vice_record.record(os.path.join(a.out, s + '.prg'), os.path.join(a.out, s + '.dump.txt'),
                           SCENES[s], dump=True)
        print('dumped', s, flush=True)
    with ThreadPoolExecutor(4) as pool:         # (each its own VICE, in warp mode)
        list(pool.map(dump, scenes))
    if not a.no_wav:
        jobs = [vice_record.Recording(os.path.join(a.out, s + '.prg'),
                                      os.path.join(a.out, '%s-%s.wav' % (s, a.sid)),
                                      SCENES[s], sid=a.sid).start() for s in scenes]
        for s, job in sorted(zip(scenes, jobs), key=lambda x: SCENES[x[0]]):
            print('recorded', job.finish(), flush=True)
