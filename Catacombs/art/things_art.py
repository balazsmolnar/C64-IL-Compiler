#!/usr/bin/env python3
"""
The loot, the chests that bite, the Reaper and the speech bubble's frames
(Item.cs, Vermin.cs, Bubble.cs).

    python Catacombs/art/things_art.py

Writes art/build/things_mc.spr, art/build/things_hi.spr and a preview,
.debug-tmp/things.png. Conventions (letters, shared colours, key light from
the upper left, soles on row 17) are characters_art.py's.
"""
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import characters_art as A          # noqa: E402  (check, sheet, colours)
from characters_frames import blank, done, hi, shadow   # noqa: E402
import c64spr                       # noqa: E402

MC, HI = {}, {}


def lying(rows, half=5, top=None):
    """Rows bottom-aligned on row 17, with the ground shadow."""
    top = 18 - len(rows) if top is None else top
    g = [list("............") for _ in range(top)] + [list(r) for r in rows]
    g += [list("............") for _ in range(21 - len(g))]
    shadow(g, 6, 17, half)
    return done(g)


MC["chalice"] = lying([
    ".KKKKKKKK...",
    "KYNNNNNNYK..",
    "KYYYYYYNNK..",
    "KYKYYKYNNK..",
    "KYYYYYYNNK..",
    ".KYYYYNNK...",
    "..KYYNNK....",
    "...KYNK.....",
    "...KYNK.....",
    "..KYYNNK....",
    ".KYYYYNNK...",
    ".KKKKKKKK...",
], half=4)
MC["crown"] = lying([
    ".KK..KK..KK.",
    "KYYKKYYKKYNK",
    ".KYKKYYKKNK.",
    ".KYYKYNKYNK.",
    ".KYYYYYYNNK.",
    ".KYYYYYNNNK.",
    ".KYKYYKYKNK.",
    ".KYYYYYNNNK.",
    ".KNNNNNNNNK.",
    "..KKKKKKKK..",
], half=5)
MC["idol"] = lying([
    "..KKKKKK....",
    ".KgggggNK...",
    "KggggggNNK..",
    "KgKKggKKNK..",
    "KgKKggKKNK..",
    "KggggggNNK..",
    "KgKgKgKgNK..",
    ".KgKgKgNK...",
    "..KgggNK....",
    ".KggggNNK...",
    "KgKgggNKNK..",
    "KgKgggNKNK..",
    ".KKNNNNKK...",
    ".KNNNNNNK...",
    ".KKKKKKKK...",
], half=5)
MC["chest"] = lying([
    ".KKKKKKKKKK.",
    "KYNNNNNNNNYK",
    "KYNNNNNNNNYK",
    "KYNNNNNNNNYK",
    "KYYYYKKYYYYK",
    "KKKKKYYKKKKK",
    "KYNNKYYKNNYK",
    "KYNNNKKNNNYK",
    "KYNNNNNNNNYK",
    "KYYYYYYYYYYK",
    "KKKKKKKKKKKK",
], half=6)
MC["chest_open"] = lying([
    ".KKKKKKKKKK.",
    "KYNNNNNNNNYK",
    "KYNNNNNNNNYK",
    "KYYYYYYYYYYK",
    "KKKKKKKKKKKK",
    "KKKKKKKKKKKK",
    "KNKKKKKKKKNK",
    "KYYYYYYYYYYK",
    "KYNNKYYKNNYK",
    "KYNNNKKNNNYK",
    "KYNNNNNNNNYK",
    "KYYYYYYYYYYK",
    "KKKKKKKKKKKK",
], half=6)
MC["mimic"] = lying([
    ".KKKKKKKKKK.",
    "KNNWWNNWWNNK",
    "KNNWKNNKWNNK",
    "KNNNNNNNNNNK",
    "KWNWNWWNWNWK",
    "KWKWKWWKWKWK",
    "KKKKKKKKKKKK",
    "KKKKKKKKKKKK",
    "KKWKWKKWKWKK",
    "KNWNWNNWNWNK",
    "KNNNNKKNNNNK",
    "KNNNNNNNNNNK",
    "KNNNNNNNNNNK",
    "KKKKKKKKKKKK",
], half=6)
MC["potion"] = lying([
    "....KKK.....",
    "...KNNNK....",
    "....KKK.....",
    "....KSK.....",
    "....KSK.....",
    "...KSSNK....",
    "..KSKSSNK...",
    ".KSKSSSNNK..",
    ".KSSSSSSNK..",
    ".KSSSSSNNK..",
    "..KSNNNNK...",
    "...KKKKK....",
], half=4)
MC["chicken"] = lying([       # a roast bird on a plate: how long has it been down here?
    "........KK..",
    ".......KLLK.",
    "...KKKKKLK..",
    "..KLLLLKNK..",
    ".KNNNNNNNK..",
    "KNNLNNNNNK..",
    "KNLNNNNNNNK.",
    "KNNNNNNNNNK.",
    "LKNNNNNNNKL.",
    "LLKKKKKKKLL.",
    ".LLLLLLLLL..",
], half=5)
_reaper = [
    "...BBBB.KKKK",
    "..BBBBBBKNKK",
    ".BBKKKKBBN.K",
    ".BKKKKKKBN..",
    ".BKBKKBKBN..",
    ".BKKKKKKBN..",
    ".BBKBBKBBN..",
    "..BKBBKBBN..",
    ".BBBKKBBBN..",
    "BBBBBBBBBBB.",
    "BKBBBBBBKBB.",
    "BKBBBBBBBN..",
    "BBKBBBKBBN..",
    ".BKBBBKBBN..",
    ".BKBKBKBBN..",
    ".BBBKBBKBN..",
]
_reaper = [r.replace("L", "B") for r in _reaper]
MC["reaper0"] = done([list(r) for r in _reaper + [
    "..BKBB.KBN..",
    "..B.BB.B.N..",
    "....B..B.N..",
    "....B...B...",
    "............"]])
MC["reaper1"] = done([list(r) for r in ["............"] + _reaper + [
    ".BBKBB.BBN..",
    ".B..BB..BN..",
    ".B...B...N..",
    "....B......."]])

HI["splat"] = hi({12: "7 15", 13: "4 9-10 13 18", 14: "8-14 16", 15: "3 6-16 20", 16: "5-18", 17: "2 6-17 21",
                  18: "8-15 19", 19: "5 11-12 17"}, "g")
HI["bubble0"] = done(blank(24))         # drawn at run time (Bubble.cs)
HI["bubble1"] = done(blank(24))

MC_ORDER = ["chalice", "crown", "idol", "chest", "chest_open", "mimic", "potion", "chicken", "reaper0", "reaper1"]
HI_ORDER = ["splat", "bubble0", "bubble1"]


def main():
    for order, table, width, name, kw in (
            (MC_ORDER, MC, 12, "things_mc", dict(multicolor=True, px=1, mc1=A.MC1, mc2=A.MC2)),
            (HI_ORDER, HI, 24, "things_hi", {})):
        for n in order:
            if width == 12 and len(A.own_colour(table[n])) > 1:
                raise ValueError("%s: more than one own colour" % n)
        A.sheet(order, table, width).save(os.path.join(A.SRC, name + ".png"))
        c64spr.convert(os.path.join(A.SRC, name + ".png"), os.path.join(A.OUT, name + ".spr"), quiet=True, **kw)
        print(name, " ".join("%d=%s" % (i, n) for i, n in enumerate(order)))
    W = 28
    im = Image.new("RGBA", (W * len(MC_ORDER), 23), A.P[11] + (255,))
    for i, n in enumerate(MC_ORDER):
        s = A.frame_image(MC[n], 12).resize((24, 21), Image.NEAREST)
        im.paste(s, (i * W + 2, 1), s)
    os.makedirs(A.TMP, exist_ok=True)
    im.resize((im.width * 5, im.height * 5), Image.NEAREST).save(os.path.join(A.TMP, "things.png"))


if __name__ == "__main__":
    main()
