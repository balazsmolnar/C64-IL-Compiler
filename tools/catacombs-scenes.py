"""Builds several Catacombs scenes at once and screenshots each in warp mode.

    python tools/catacombs-scenes.py ENC ROOM4 CHAR_WALK@4,5,6 @4,8

Each argument is SCENE[@seconds,seconds,...]: emulated seconds from power-on
at which to take a picture (default 4,5,6; the program starts about 3 seconds
in). An empty scene name is the real game. Everything a scene builds has its
own folders, so they build and run in parallel; Compiler and C64Lib are built
once up front. Pictures land in .debug-tmp/shots/SCENE-1.png ..., plus one
contact sheet .debug-tmp/shots/SCENE.png.

No keys are sent (AAA-BRIEF.md): a scene has to reach its state by itself.
Each VICE has its own monitor port and config and is closed by its own pid.

    --mem LABEL[:n]   also print n bytes (default 1) at a label after each shot
"""
import argparse, glob, os, re, shutil, socket, subprocess, sys, time
from concurrent.futures import ThreadPoolExecutor
from PIL import Image

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
from vice_record import VICE, PAL_CLOCK, _free_port
TASS = os.environ.get('TASS_EXE', r'c:\tools\64tass-1.60.3243\64tass.exe')
OUT = os.path.join(ROOT, '.debug-tmp', 'shots')


def _monitor(port, command, quiet=0.06):
    """One monitor command, its answer read until `quiet` seconds of silence."""
    with socket.create_connection(('127.0.0.1', port), timeout=5) as s:
        s.sendall(command.encode() + b'\n')
        s.settimeout(quiet)
        data = b''
        try:
            while True:
                chunk = s.recv(4096)
                if not chunk:
                    break
                data += chunk
        except (socket.timeout, OSError):
            pass
        try:
            s.sendall(b'x\n')
        except OSError:
            pass
        return data.decode('latin-1')


def run(args, **kw):
    r = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace', **kw)
    if r.returncode:
        raise RuntimeError('FAILED: %s\n%s' % (' '.join(args), r.stdout[-6000:]))
    return r.stdout


def compile_cs(scene, out):
    """What Catacombs.csproj does for a scene, straight through csc: about a
    second, and nothing shared between builds running side by side."""
    os.makedirs(out, exist_ok=True)
    cat = os.path.join(ROOT, 'Catacombs')
    dotnet = os.path.dirname(shutil.which('dotnet'))
    newest = lambda pattern: sorted(glob.glob(pattern), key=lambda p: [int(n) for n in re.findall(r'\d+', os.path.relpath(p, dotnet))])[-1]
    csc = newest(os.path.join(dotnet, 'sdk', '10.*', 'Roslyn', 'bincore', 'csc.dll'))
    refs = newest(os.path.join(dotnet, 'packs', 'Microsoft.NETCore.App.Ref', '10.*', 'ref', 'net10.0'))
    lib = os.path.join(out, 'C64Lib.dll')
    shutil.copy(os.path.join(ROOT, 'C64Lib', 'bin', 'Debug', 'netstandard2.1', 'C64Lib.dll')
                if os.path.exists(os.path.join(ROOT, 'C64Lib', 'bin', 'Debug', 'netstandard2.1', 'C64Lib.dll'))
                else os.path.join(ROOT, 'Compiler', 'bin', 'Debug', 'C64Lib.dll'), lib)
    defines = ['DEBUG', 'TRACE']
    if scene:
        defines += ['SCENE', 'SCENE_' + scene]
        if scene.startswith('CHAR_'):
            defines.append('SCENE_CHARS')
        if scene.startswith('ENC'):
            defines.append('SCENE_ENCOUNTER')
    args = ['-nologo', '-noconfig', '-nostdlib+', '-optimize+', '-debug:portable', '-target:exe', '-langversion:latest', '-nowarn:CS8632',
            '-out:' + os.path.join(out, 'Catacombs.dll'), '-define:' + ';'.join(defines), '-r:' + lib]
    args += ['-r:' + r for r in glob.glob(os.path.join(refs, '*.dll'))]
    for f in glob.glob(os.path.join(cat, 'art', 'build', '*.*')):
        args.append('-resource:%s,%s' % (f, os.path.basename(f)))
    for f in ('music.asm', 'music_test.asm'):
        args.append('-resource:%s,Catacombs.audio.%s' % (os.path.join(cat, 'audio', f), f))
    args += glob.glob(os.path.join(cat, '*.cs')) + glob.glob(os.path.join(cat, 'audio', '*.cs'))
    rsp = os.path.join(out, 'csc.rsp')
    with open(rsp, 'w') as f:
        f.write('\n'.join('"%s"' % a if ' ' in a else a for a in args))
    run(['dotnet', csc, '-noconfig', '@' + rsp])


def build(scene):
    name = 'zz_' + (scene or 'GAME').lower()
    base = os.path.join(OUT, 'build', name)
    asm_dir, asm_entry = os.path.join(ROOT, 'asm', name), os.path.join(ROOT, 'asm', name + '.asm')
    os.makedirs(asm_dir, exist_ok=True)
    os.makedirs(base, exist_ok=True)
    try:
        compile_cs(scene, os.path.join(base, 'bin'))
        run([os.path.join(ROOT, 'Compiler', 'bin', 'Debug', 'Compiler.exe'), os.path.join(base, 'bin', 'Catacombs.dll'),
             os.path.join('..', 'asm', name), os.path.join('..', 'asm', name + '.asm'), 'program'],
            cwd=os.path.join(ROOT, 'Catacombs'))
        prg = os.path.join(base, name + '.prg')
        out = run([TASS, '-o', prg, '--long-branch', '--vice-labels', '-l', base + '.labels', '--no-monitor', asm_entry])
        return prg, base + '.labels', [l for l in out.splitlines() if l.startswith('Data:')][-2:]
    finally:
        shutil.rmtree(asm_dir, ignore_errors=True)
        if os.path.exists(asm_entry):
            os.remove(asm_entry)


def shoot(scene, times, mem, fps_limit=None):
    prg, labels, data = build(scene)
    addr = {}
    for line in open(labels):
        p = line.split()
        if len(p) == 3:
            addr[p[2].lstrip('.')] = p[1]
    port = _free_port()
    tag = scene or 'GAME'
    log = [tag + ': ' + ' | '.join(data)]
    proc = subprocess.Popen([VICE, '-config', os.path.join(OUT, 'build', tag + '.ini'), '-pal', '+sound', '-warp', '-minimized',
                             '-remotemonitor', '-remotemonitoraddress', 'ip4://127.0.0.1:%d' % port,
                             '-autostartprgmode', '1', '-autostart', prg], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    shots = []
    try:
        deadline = time.time() + 90
        i = 0
        while i < len(times) and time.time() < deadline:
            if proc.poll() is not None:
                raise RuntimeError(tag + ': VICE exited')
            try:
                m = re.search(r'Stopwatch:\s*(\d+)', _monitor(port, 'sw'))
            except OSError:
                time.sleep(0.2)
                continue
            if not m or int(m.group(1)) < times[i] * PAL_CLOCK:
                # (every question stops the emulator for a moment: ask
                # rarely while there is far to go -- warp is 10-30x)
                left = times[i] - int(m.group(1)) / PAL_CLOCK if m else 0
                time.sleep(max(0.02, min(2.0, left / 40)))
                continue
            png = os.path.join(OUT, '%s-%d.png' % (tag, i + 1))
            cmds = 'screenshot "%s" 2' % png.replace('\\', '/')
            _monitor(port, cmds, 0.15)
            for spec in mem:
                label, _, n = spec.partition(':')
                if label in addr:
                    a = int(addr[label], 16)
                    dump = _monitor(port, 'm %04x %04x' % (a, a + int(n or 1) - 1))
                    log.append('  %s @%s %s' % (label, times[i], ' '.join(re.findall(r'>C:\S+\s+((?:[0-9a-f]{2}\s+)+)', dump))))
            shots.append(png)
            i += 1
        try:
            _monitor(port, 'quit')
            proc.wait(5)
        except (OSError, subprocess.TimeoutExpired):
            pass
    finally:
        if proc.poll() is None:
            proc.kill()
    if len(shots) < len(times):
        log.append('  GAVE UP after %d of %d shots' % (len(shots), len(times)))
    ims = [Image.open(p).convert('RGB') for p in shots if os.path.exists(p)]
    # the 320x200 picture with a little border, at double size
    ims = [im.crop((28, 31, 356, 239)).resize((656, 416), Image.NEAREST) for im in ims]
    if ims:
        w, h = ims[0].size
        cols = min(2, len(ims))
        sheet = Image.new('RGB', (w * cols, h * ((len(ims) + cols - 1) // cols)))
        for k, im in enumerate(ims):
            sheet.paste(im, ((k % cols) * w, (k // cols) * h))
        sheet.save(os.path.join(OUT, tag + '.png'))
        log.append('  OK %d shots: %s' % (len(ims), os.path.join(OUT, tag + '.png')))
    return '\n'.join(log)


if __name__ == '__main__':
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('scenes', nargs='+')
    ap.add_argument('--mem', action='append', default=[])
    ap.add_argument('--no-deps', action='store_true', help='Compiler and C64Lib are already built')
    a = ap.parse_args()
    os.makedirs(OUT, exist_ok=True)
    if not a.no_deps:
        run(['dotnet', 'build', os.path.join(ROOT, 'Catacombs', 'Catacombs.csproj'), '-nologo', '-v', 'q'])
    jobs = []
    for s in a.scenes:
        name, _, t = s.partition('@')
        jobs.append((name, [float(x) for x in t.split(',')] if t else [4, 5, 6]))

    def safe(j):
        try:
            return shoot(j[0], j[1], a.mem)
        except Exception as e:
            return '%s: %s' % (j[0] or 'GAME', e)
    with ThreadPoolExecutor(6) as ex:
        for r in ex.map(safe, jobs):
            print(r, flush=True)
